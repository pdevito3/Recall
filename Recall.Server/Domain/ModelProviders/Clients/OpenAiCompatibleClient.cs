namespace Recall.Server.Domain.ModelProviders.Clients;

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// The wire format of <c>GET {base}/models</c>, <c>POST {base}/chat/completions</c>, and <c>POST {base}/audio/transcriptions</c>. A completion asks for a stream, because
/// only a stream shows the progress of a model that works for minutes. A server that ignores the request answers with one
/// object, and the idle limit then bounds its whole answer.
/// </summary>
public sealed partial class OpenAiCompatibleClient(IHttpClientFactory httpClientFactory, ProviderLimits limits, TimeProvider timeProvider)
{
    private const string StreamMediaType = "text/event-stream";
    private const string DataPrefix = "data:";
    private const string EndOfStream = "[DONE]";

    public async Task<ProviderReply<IReadOnlyList<ProviderModel>>> ListModelsAsync(ModelEndpoint endpoint, CancellationToken cancellationToken)
        => await ProviderCall.RunAsync<IReadOnlyList<ProviderModel>>(ModelCall.Of(ModelCall.ListModels, endpoint, model: null), limits.Listing, async limit =>
        {
            using var request = RequestTo(endpoint, HttpMethod.Get, "models");
            using var response = await SendAsync(request, limit);
            var body = await response.Content.ReadAsStringAsync(limit);
            if (!response.IsSuccessStatusCode)
                return new ProviderReply<IReadOnlyList<ProviderModel>>.Failed(ProviderFailureText.ForStatus(endpoint.Kind, (int)response.StatusCode, body, endpoint.ApiKey));

            return JsonSerializer.Deserialize(body, ProviderJson.Default.ModelList)?.Data is { } data
                ? new ProviderReply<IReadOnlyList<ProviderModel>>.Answered(data.Where(m => !string.IsNullOrWhiteSpace(m.Id)).Select(m => new ProviderModel(m.Id!, m.Id!)).ToList())
                : new ProviderReply<IReadOnlyList<ProviderModel>>.Failed(ProviderFailureText.Unusable());
        }, cancellationToken);

    public async Task<ProviderReply<string>> CompleteAsync(ModelEndpoint endpoint, string model, string instructions, string text, CancellationToken cancellationToken)
        => await ProviderCall.RunAsync<string>(ModelCall.Of(ModelCall.Chat, endpoint, model), limits.Call, limit => WordWatch.RunAsync<ProviderReply<string>>(limits.NoWords, timeProvider, async watch =>
        {
            using var request = RequestTo(endpoint, HttpMethod.Post, "chat/completions");
            request.Content = JsonContent.Create(
                new ChatRequest(model, Stream: true, [new ChatMessage("system", instructions), new ChatMessage("user", text)]),
                ProviderJson.Default.ChatRequest);

            using var response = await SendAsync(request, watch.Token);
            if (!response.IsSuccessStatusCode)
                return new ProviderReply<string>.Failed(ProviderFailureText.ForStatus(endpoint.Kind, (int)response.StatusCode, await response.Content.ReadAsStringAsync(watch.Token), endpoint.ApiKey));

            var answer = response.Content.Headers.ContentType?.MediaType == StreamMediaType
                ? await TextOfStreamAsync(response, watch)
                : AnswerOf(JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(watch.Token), ProviderJson.Default.ChatCompletion));
            return answer is not null
                ? answer
                : new ProviderReply<string>.Failed(ProviderFailureText.Unusable());
        }, limit), cancellationToken);

    /// <summary>
    /// One part of the audio as a WAV file, in the multipart form of the OpenAI reference. Only <c>json</c> is a format that each
    /// transcription model of OpenAI takes, and its <c>text</c> holds the words. A <c>text</c> that is empty is a part with no speech.
    /// A <paramref name="prompt"/> goes out only to a model that takes one.
    /// </summary>
    public async Task<ProviderReply<HeardAudio>> TranscribeAsync(ModelEndpoint endpoint, string model, byte[] wav, string? prompt, CancellationToken cancellationToken)
        => await ProviderCall.RunAsync<HeardAudio>(ModelCall.Of(ModelCall.Transcription, endpoint, model), limits.AudioCall, async limit =>
        {
            using var request = RequestTo(endpoint, HttpMethod.Post, "audio/transcriptions");
            var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "audio.wav");
            form.Add(new StringContent(model), "model");
            form.Add(new StringContent("json"), "response_format");
            if (!string.IsNullOrEmpty(prompt) && TakesPrompt(model))
                form.Add(new StringContent(prompt), "prompt");
            request.Content = form;

            using var response = await httpClientFactory.CreateClient(ModelProviderHttp.AudioClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit);
            var body = await response.Content.ReadAsStringAsync(limit);
            if (!response.IsSuccessStatusCode)
                return new ProviderReply<HeardAudio>.Failed(ProviderFailureText.ForStatus(endpoint.Kind, (int)response.StatusCode, body, endpoint.ApiKey));

            return JsonSerializer.Deserialize(body, ProviderJson.Default.Transcription) is { Text: { } text } transcription
                ? new ProviderReply<HeardAudio>.Answered(new HeardAudio(text, transcription.Usage is { Type: "tokens", OutputTokens: { } tokens } && tokens >= limits.AudioOutputTokens))
                {
                    Usage = transcription.Usage is { Type: "tokens" } usage ? new TokenUsage(usage.InputTokens, usage.OutputTokens) : null,
                }
                : new ProviderReply<HeardAudio>.Failed(ProviderFailureText.Unusable());
        }, cancellationToken);

    // The reference of Create transcription says that gpt-4o-transcribe-diarize does not support the field. A dated or a
    // later name of it holds the same words.
    private static bool TakesPrompt(string model) => !model.Contains("transcribe-diarize", StringComparison.OrdinalIgnoreCase);

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => await httpClientFactory.CreateClient(ModelProviderHttp.ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    // Only a natural stop holds the whole answer. "length" is a cut answer, and "content_filter" left words out.
    private static ProviderReply<string>.Answered? AnswerOf(ChatCompletion? completion)
        => completion?.Choices is [{ FinishReason: "stop", Message.Content: { Length: > 0 } content }, ..]
            ? new ProviderReply<string>.Answered(content) { Usage = UsageOf(completion.Usage) }
            : null;

    private static TokenUsage? UsageOf(ChatUsage? usage) => usage is null ? null : new TokenUsage(usage.PromptTokens, usage.CompletionTokens);

    // A comment line is a keep-alive, a chunk can have no choice, and its content can be null. A stream that ends with no
    // finish reason was cut on the way, and a later try can work. A 200 with no event at all is some other service, and the
    // same bytes come again. A server sends the counts of tokens in a chunk of its own, and only some servers send them.
    private async Task<ProviderReply<string>.Answered?> TextOfStreamAsync(HttpResponseMessage response, WordWatch watch)
    {
        await using var body = await response.Content.ReadAsStreamAsync(watch.Token);
        using var reader = new StreamReader(body, Encoding.UTF8);
        var words = new StringBuilder();
        var hasEvent = false;
        string? finishReason = null;
        ChatUsage? usage = null;
        while (await reader.ReadLineAsync(watch.Token) is { } line)
        {
            if (!line.StartsWith(DataPrefix, StringComparison.Ordinal))
                continue;

            hasEvent = true;
            var data = line[DataPrefix.Length..].Trim();
            if (data == EndOfStream)
                break;

            var chunk = JsonSerializer.Deserialize(data, ProviderJson.Default.StreamChunk);
            if (chunk?.Error is not null)
                throw new ProviderSilentException();
            usage = chunk?.Usage ?? usage;
            if (chunk?.Choices is not [var choice, ..])
                continue;

            words.Append(choice.Delta?.Content);
            watch.Saw(choice.Delta?.Content);
            watch.Saw(ThoughtIn(choice.Delta?.ReasoningContent));
            watch.Saw(ThoughtIn(choice.Delta?.Reasoning));
            if (words.Length > limits.AnswerCharacters)
                throw new ProviderAnswerTooLargeException();
            finishReason = choice.FinishReason ?? finishReason;
        }

        if (finishReason is null && hasEvent)
            throw new ProviderSilentException();

        return finishReason == "stop" && words.Length > 0
            ? new ProviderReply<string>.Answered(words.ToString()) { Usage = UsageOf(usage) }
            : null;
    }

    // Servers differ on the form of a thought: a string or an object. Only the progress matters, so any form that holds a word counts,
    // and an empty object or a list of empty strings in each keep-alive does not.
    private static string? ThoughtIn(JsonElement? thought) => thought is { } value && HoldsWords(value) ? value.GetRawText() : null;

    private static bool HoldsWords(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => !string.IsNullOrWhiteSpace(value.GetString()),
        JsonValueKind.Object => value.EnumerateObject().Any(field => HoldsWords(field.Value)),
        JsonValueKind.Array => value.EnumerateArray().Any(HoldsWords),
        _ => false,
    };

    private static HttpRequestMessage RequestTo(ModelEndpoint endpoint, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, $"{endpoint.BaseUrl}/{path}");
        if (endpoint.ApiKey is { } key)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return request;
    }

    private sealed record ChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages);

    private sealed record ChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);

    private sealed record Transcription(
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("usage")] TranscriptionUsage? Usage = null);

    private sealed record TranscriptionUsage(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("output_tokens")] long? OutputTokens,
        [property: JsonPropertyName("input_tokens")] long? InputTokens);

    private sealed record ChatUsage(
        [property: JsonPropertyName("prompt_tokens")] long? PromptTokens,
        [property: JsonPropertyName("completion_tokens")] long? CompletionTokens);

    private sealed record ModelList([property: JsonPropertyName("data")] IReadOnlyList<ModelRow>? Data);

    private sealed record ModelRow([property: JsonPropertyName("id")] string? Id);

    private sealed record ChatCompletion(
        [property: JsonPropertyName("choices")] IReadOnlyList<Choice>? Choices,
        [property: JsonPropertyName("usage")] ChatUsage? Usage);

    private sealed record Choice(
        [property: JsonPropertyName("message")] ChoiceMessage? Message,
        [property: JsonPropertyName("finish_reason")] string? FinishReason);

    private sealed record ChoiceMessage(
        [property: JsonPropertyName("content")] string? Content,
        [property: JsonPropertyName("reasoning_content")] JsonElement? ReasoningContent = null,
        [property: JsonPropertyName("reasoning")] JsonElement? Reasoning = null);

    private sealed record StreamChunk(
        [property: JsonPropertyName("choices")] IReadOnlyList<StreamChoice>? Choices,
        [property: JsonPropertyName("error")] JsonElement? Error,
        [property: JsonPropertyName("usage")] ChatUsage? Usage);

    private sealed record StreamChoice(
        [property: JsonPropertyName("delta")] ChoiceMessage? Delta,
        [property: JsonPropertyName("finish_reason")] string? FinishReason);

    [JsonSerializable(typeof(ChatRequest))]
    [JsonSerializable(typeof(ModelList))]
    [JsonSerializable(typeof(ChatCompletion))]
    [JsonSerializable(typeof(Transcription))]
    [JsonSerializable(typeof(StreamChunk))]
    private sealed partial class ProviderJson : JsonSerializerContext;
}

/// <summary>The words of one part of audio. <paramref name="Cut"/> means that the model stopped at its output limit, so words are missing.</summary>
public sealed record HeardAudio([property: Sensitive] string Text, bool Cut);
