namespace Recall.Server.Domain.ModelProviders.Clients;

using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

/// <summary>
/// Amazon Bedrock through <c>POST {base}/model/{modelId}/converse-stream</c>. Converse is the one API of Bedrock that each of its
/// chat models takes, Claude and Nova too: its OpenAI-compatible Chat Completions takes no Claude and no Nova model (read on
/// 13 December 2026). The key is a Bedrock API key, which goes as a bearer token. The base URL is the runtime endpoint of a
/// region, and the model list comes from the control plane of the same region. The answer is an AWS event stream of binary
/// frames, not server-sent events.
/// </summary>
public sealed partial class BedrockClient(IHttpClientFactory httpClientFactory, ProviderLimits limits)
{
    public const string EventStreamMediaType = "application/vnd.amazon.eventstream";

    /// <summary>The header of each AWS error. A body without it is the page of some other service, and its words stay hidden.</summary>
    private const string ErrorTypeHeader = "x-amzn-ErrorType";

    private const string RuntimeHostPrefix = "bedrock-runtime";
    private const string ControlHostPrefix = "bedrock";
    private const string OnDemand = "ON_DEMAND";
    private const string FoundationModelArnPart = ":foundation-model/";
    private const string NaturalStop = "end_turn";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The text models that run on demand by their own ID, and each system inference profile of a text model. A new Claude model
    /// runs only through a profile such as <c>us.anthropic...</c>, and a call with its own ID gets a 400. An embedding model is
    /// left out, because it gives no words.
    /// </summary>
    public async Task<ProviderReply<IReadOnlyList<ProviderModel>>> ListModelsAsync(ModelEndpoint endpoint, CancellationToken cancellationToken)
        => await ProviderCall.RunAsync<IReadOnlyList<ProviderModel>>(ModelCall.Of(ModelCall.ListModels, endpoint, model: null), limits.Listing, async limit =>
        {
            var control = ControlPlaneOf(endpoint.BaseUrl!);
            var (failure, foundation) = await GetAsync(endpoint, $"{control}/foundation-models?byOutputModality=TEXT", Json.Default.FoundationModelList, limit);
            if (failure is not null)
                return failure;

            var summaries = foundation?.ModelSummaries?.Where(m => !string.IsNullOrWhiteSpace(m.ModelId)).ToList() ?? [];
            var textModels = summaries.Select(m => m.ModelId!).ToHashSet(StringComparer.Ordinal);
            var models = summaries
                .Where(m => m.InferenceTypesSupported?.Contains(OnDemand) == true)
                .Select(m => new ProviderModel(m.ModelId!, m.ModelName ?? m.ModelId!))
                .ToList();

            // nextToken comes from the provider, so a page limit ends a list that never ends.
            string? next = null;
            for (var page = 0; page < limits.ModelPages && models.Count < limits.Models; page++)
            {
                var url = $"{control}/inference-profiles?type=SYSTEM_DEFINED&maxResults={limits.ModelsInAPage}" + (next is null ? string.Empty : $"&nextToken={Uri.EscapeDataString(next)}");
                (failure, var profiles) = await GetAsync(endpoint, url, Json.Default.InferenceProfileList, limit);
                if (failure is not null)
                    return failure;

                models.AddRange((profiles?.InferenceProfileSummaries ?? [])
                    .Where(p => !string.IsNullOrWhiteSpace(p.InferenceProfileId) && p.Models?.Any(m => textModels.Contains(FoundationModelIdOf(m.ModelArn))) == true)
                    .Select(p => new ProviderModel(p.InferenceProfileId!, p.InferenceProfileName ?? p.InferenceProfileId!)));
                next = profiles?.NextToken;
                if (string.IsNullOrEmpty(next))
                    break;
            }

            return new ProviderReply<IReadOnlyList<ProviderModel>>.Answered(models);
        }, cancellationToken);

    /// <summary>
    /// No <c>maxTokens</c> goes out: the reference of InferenceConfiguration says that its default is the largest value that the
    /// model takes, and a higher value gets a 400.
    /// </summary>
    public async Task<ProviderReply<string>> CompleteAsync(ModelEndpoint endpoint, string model, string instructions, string text, CancellationToken cancellationToken)
        => await ProviderCall.RunAsync<string>(ModelCall.Of(ModelCall.Chat, endpoint, model), limits.Call, limit => WordWatch.RunAsync<ProviderReply<string>>(limits.NoWords, async watch =>
        {
            // An ID can be an ARN, which holds ":" and "/", so it goes as one escaped segment.
            using var request = RequestTo(endpoint, HttpMethod.Post, $"{endpoint.BaseUrl}/model/{Uri.EscapeDataString(model)}/converse-stream");
            request.Content = JsonContent.Create(
                new ConverseRequest([new Message("user", [new TextBlock(text)])], [new TextBlock(instructions)]),
                Json.Default.ConverseRequest);

            using var response = await SendAsync(request, watch.Token);
            if (!response.IsSuccessStatusCode)
                return FailureOf<string>(endpoint, response, await response.Content.ReadAsStringAsync(watch.Token));

            var answer = response.Content.Headers.ContentType?.MediaType == EventStreamMediaType ? await TextOfStreamAsync(response, watch) : null;
            return answer is not null
                ? answer
                : new ProviderReply<string>.Failed(ProviderFailureText.Unusable());
        }, limit), cancellationToken);

    /// <summary>
    /// The control plane of a region has the host of its runtime with <c>bedrock</c> in place of <c>bedrock-runtime</c>, also for
    /// FIPS (<c>bedrock-runtime-fips</c>). A host of another form, such as a proxy, serves both under its own base.
    /// </summary>
    public static string ControlPlaneOf(string baseUrl)
    {
        var address = new UriBuilder(baseUrl);
        if (address.Host.StartsWith(RuntimeHostPrefix, StringComparison.OrdinalIgnoreCase))
            address.Host = ControlHostPrefix + address.Host[RuntimeHostPrefix.Length..];
        return address.Uri.AbsoluteUri.TrimEnd('/');
    }

    private static string FoundationModelIdOf(string? arn)
        => arn?.IndexOf(FoundationModelArnPart, StringComparison.Ordinal) is int at and >= 0 ? arn[(at + FoundationModelArnPart.Length)..] : string.Empty;

    private async Task<(ProviderReply<IReadOnlyList<ProviderModel>>.Failed? Failure, T? Value)> GetAsync<T>(ModelEndpoint endpoint, string url, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        using var request = RequestTo(endpoint, HttpMethod.Get, url);
        using var response = await SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            return (FailureOf<IReadOnlyList<ProviderModel>>(endpoint, response, body), default);

        return JsonSerializer.Deserialize(body, type) is { } value
            ? (null, value)
            : (new ProviderReply<IReadOnlyList<ProviderModel>>.Failed(ProviderFailureText.Unusable()), default);
    }

    private static ProviderReply<T>.Failed FailureOf<T>(ModelEndpoint endpoint, HttpResponseMessage response, string body)
        => new(ProviderFailureText.ForStatus(ModelProviderKind.Bedrock, (int)response.StatusCode, response.Headers.Contains(ErrorTypeHeader) ? body : null, endpoint.ApiKey));

    // A stream that ends with no stop reason was cut on the way, and a later try can work. So can an exception frame: Bedrock
    // sends one for a throttle, a fault of the model, or a time-out after the 200. Its words are not shown, as with the other
    // kinds. A 200 with no frame at all is some other service, and the same bytes come again. Only "end_turn" holds the whole
    // answer: "max_tokens" is a cut answer, and "guardrail_intervened" and "content_filtered" left words out.
    private async Task<ProviderReply<string>.Answered?> TextOfStreamAsync(HttpResponseMessage response, WordWatch watch)
    {
        await using var body = await response.Content.ReadAsStreamAsync(watch.Token);
        var words = new StringBuilder();
        var hasEvent = false;
        string? stopReason = null;
        TokenCounts? usage = null;
        while (await EventFrame.ReadAsync(body, limits.StreamLineBytes, watch.Token) is { } frame)
        {
            hasEvent = true;
            if (frame.MessageType != "event")
                throw new ProviderSilentException();

            switch (frame.EventType)
            {
                case "contentBlockDelta":
                    var delta = JsonSerializer.Deserialize(frame.Payload, Json.Default.BlockDeltaEvent)?.Delta;
                    words.Append(delta?.Text);
                    watch.Saw(delta?.Text);
                    watch.Saw(delta?.ReasoningContent?.Text);
                    watch.Saw(delta?.ReasoningContent?.Signature);
                    watch.Saw(delta?.ReasoningContent?.RedactedContent);
                    if (words.Length > limits.AnswerCharacters)
                        throw new ProviderAnswerTooLargeException();
                    break;
                case "messageStop":
                    stopReason = JsonSerializer.Deserialize(frame.Payload, Json.Default.MessageStopEvent)?.StopReason ?? stopReason;
                    break;
                case "metadata":
                    usage = JsonSerializer.Deserialize(frame.Payload, Json.Default.MetadataEvent)?.Usage ?? usage;
                    break;
            }
        }

        if (stopReason is null && hasEvent)
            throw new ProviderSilentException();

        return stopReason == NaturalStop && words.Length > 0
            ? new ProviderReply<string>.Answered(words.ToString()) { Usage = usage is null ? null : new TokenUsage(usage.InputTokens, usage.OutputTokens) }
            : null;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => await httpClientFactory.CreateClient(ModelProviderHttp.ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    private static HttpRequestMessage RequestTo(ModelEndpoint endpoint, HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    /// <summary>
    /// One message of the AWS event stream: the total length and the length of the headers as big-endian 32-bit counts, a CRC of
    /// those 8 bytes, the headers, the payload, and a CRC of the whole message. TLS already guards each byte, so the CRCs go unread.
    /// </summary>
    private sealed record EventFrame(string? MessageType, string? EventType, string Payload)
    {
        private const int PreludeBytes = 12;
        private const int CrcBytes = 4;

        /// <summary>Null at a clean end between two frames. An end inside a frame is a cut stream.</summary>
        public static async Task<EventFrame?> ReadAsync(Stream body, long frameLimit, CancellationToken cancellationToken)
        {
            var prelude = new byte[PreludeBytes];
            var read = await body.ReadAtLeastAsync(prelude, PreludeBytes, throwOnEndOfStream: false, cancellationToken);
            if (read == 0)
                return null;
            if (read < PreludeBytes)
                throw new ProviderSilentException();

            var total = BinaryPrimitives.ReadUInt32BigEndian(prelude);
            var headersLength = BinaryPrimitives.ReadUInt32BigEndian(prelude.AsSpan(4));
            if (total > frameLimit)
                throw new ProviderAnswerTooLargeException();
            if (total < PreludeBytes + CrcBytes || headersLength > total - PreludeBytes - CrcBytes)
                throw new InvalidDataException("The frame of an event stream has lengths that do not fit.");

            var rest = new byte[total - PreludeBytes];
            if (await body.ReadAtLeastAsync(rest, rest.Length, throwOnEndOfStream: false, cancellationToken) < rest.Length)
                throw new ProviderSilentException();

            var headers = HeadersOf(rest.AsSpan(0, (int)headersLength));
            var payload = StrictUtf8.GetString(rest.AsSpan((int)headersLength, rest.Length - (int)headersLength - CrcBytes));
            return new EventFrame(headers.GetValueOrDefault(":message-type"), headers.GetValueOrDefault(":event-type"), payload);
        }

        /// <summary>Keeps each header of type string. A header of another type is skipped by the size of its type.</summary>
        private static Dictionary<string, string> HeadersOf(ReadOnlySpan<byte> bytes)
        {
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            var at = 0;
            while (at < bytes.Length)
            {
                var nameLength = bytes[at++];
                var name = StrictUtf8.GetString(Slice(bytes, at, nameLength));
                at += nameLength;
                var type = Slice(bytes, at, 1)[0];
                at++;
                switch (type)
                {
                    case 0 or 1:
                        break;
                    case 2:
                        at += 1;
                        break;
                    case 3:
                        at += 2;
                        break;
                    case 4:
                        at += 4;
                        break;
                    case 5 or 8:
                        at += 8;
                        break;
                    case 9:
                        at += 16;
                        break;
                    case 6 or 7:
                        var length = BinaryPrimitives.ReadUInt16BigEndian(Slice(bytes, at, 2));
                        at += 2;
                        var value = Slice(bytes, at, length);
                        at += length;
                        if (type == 7)
                            headers[name] = StrictUtf8.GetString(value);
                        break;
                    default:
                        throw new InvalidDataException("A header of an event stream has a type that is not known.");
                }
            }

            if (at != bytes.Length)
                throw new InvalidDataException("The headers of an event stream end past their length.");
            return headers;
        }

        private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> bytes, int at, int length)
            => at + length <= bytes.Length ? bytes.Slice(at, length) : throw new InvalidDataException("The headers of an event stream end past their length.");
    }

    private sealed record ConverseRequest(
        [property: JsonPropertyName("messages")] IReadOnlyList<Message> Messages,
        [property: JsonPropertyName("system")] IReadOnlyList<TextBlock> System);

    private sealed record Message(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] IReadOnlyList<TextBlock> Content);

    private sealed record TextBlock([property: JsonPropertyName("text")] string Text);

    private sealed record BlockDeltaEvent([property: JsonPropertyName("delta")] BlockDelta? Delta);

    private sealed record BlockDelta(
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("reasoningContent")] ReasoningDelta? ReasoningContent);

    private sealed record ReasoningDelta(
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("signature")] string? Signature,
        [property: JsonPropertyName("redactedContent")] string? RedactedContent);

    private sealed record MessageStopEvent([property: JsonPropertyName("stopReason")] string? StopReason);

    private sealed record MetadataEvent([property: JsonPropertyName("usage")] TokenCounts? Usage);

    private sealed record TokenCounts(
        [property: JsonPropertyName("inputTokens")] long? InputTokens,
        [property: JsonPropertyName("outputTokens")] long? OutputTokens);

    private sealed record FoundationModelList([property: JsonPropertyName("modelSummaries")] IReadOnlyList<FoundationModel>? ModelSummaries);

    private sealed record FoundationModel(
        [property: JsonPropertyName("modelId")] string? ModelId,
        [property: JsonPropertyName("modelName")] string? ModelName,
        [property: JsonPropertyName("inferenceTypesSupported")] IReadOnlyList<string>? InferenceTypesSupported);

    private sealed record InferenceProfileList(
        [property: JsonPropertyName("inferenceProfileSummaries")] IReadOnlyList<InferenceProfile>? InferenceProfileSummaries,
        [property: JsonPropertyName("nextToken")] string? NextToken);

    private sealed record InferenceProfile(
        [property: JsonPropertyName("inferenceProfileId")] string? InferenceProfileId,
        [property: JsonPropertyName("inferenceProfileName")] string? InferenceProfileName,
        [property: JsonPropertyName("models")] IReadOnlyList<ProfileModel>? Models);

    private sealed record ProfileModel([property: JsonPropertyName("modelArn")] string? ModelArn);

    [JsonSerializable(typeof(ConverseRequest))]
    [JsonSerializable(typeof(BlockDeltaEvent))]
    [JsonSerializable(typeof(MessageStopEvent))]
    [JsonSerializable(typeof(MetadataEvent))]
    [JsonSerializable(typeof(FoundationModelList))]
    [JsonSerializable(typeof(InferenceProfileList))]
    private sealed partial class Json : JsonSerializerContext;
}
