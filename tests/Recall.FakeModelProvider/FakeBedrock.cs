namespace Recall.FakeModelProvider;

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

/// <summary>
/// Amazon Bedrock: ListFoundationModels and ListInferenceProfiles of the control plane, and ConverseStream of the runtime, under
/// one base. A Bedrock API key goes as a bearer token. Each error has the header <c>x-amzn-ErrorType</c> and a body of
/// <c>{"message": ...}</c>. A stream is the AWS event stream: binary frames with their lengths, string headers, a JSON payload,
/// and a CRC32 of the prelude and of the whole frame.
/// </summary>
public sealed partial class FakeModelProvider
{
    /// <summary>A text model that runs only through an inference profile. A call with its own ID gets a 400, as a new Claude model does.</summary>
    public const string ProfileOnlyBedrockModel = "fake.second-base-v1:0";

    /// <summary>An embedding model, and a profile of it. Neither gives words.</summary>
    public const string EmbeddingBedrockModel = "fake.embed-v1:0";

    public const string EmbeddingBedrockProfile = "us.fake.embed-v1:0";

    public const string EventStreamMediaType = "application/vnd.amazon.eventstream";

    private const string ErrorTypeHeader = "x-amzn-ErrorType";

    private static readonly string[] ConverseFields = ["messages", "system", "inferenceConfig", "additionalModelRequestFields", "additionalModelResponseFieldPaths", "guardrailConfig", "outputConfig", "performanceConfig", "promptVariables", "requestMetadata", "toolConfig"];

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var crc = (uint)n;
        for (var bit = 0; bit < 8; bit++)
            crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        return crc;
    }).ToArray();

    private static string ArnOf(string modelId) => $"arn:aws:bedrock:us-east-1::foundation-model/{modelId}";

    private async Task BedrockFoundationModels(HttpContext context)
    {
        Interlocked.Increment(ref _modelListCalls);
        if (await RefusedBedrockAsync(context))
            return;

        object[] models =
        [
            new { modelArn = ArnOf(ModelId), modelId = ModelId, modelName = "Fake Model One", providerName = "Fake", inputModalities = new[] { "TEXT" }, outputModalities = new[] { "TEXT" }, responseStreamingSupported = true, inferenceTypesSupported = new[] { "ON_DEMAND" }, modelLifecycle = new { status = "ACTIVE" } },
            new { modelArn = ArnOf(ProfileOnlyBedrockModel), modelId = ProfileOnlyBedrockModel, modelName = "Fake Model Two", providerName = "Fake", inputModalities = new[] { "TEXT" }, outputModalities = new[] { "TEXT" }, responseStreamingSupported = true, inferenceTypesSupported = new[] { "INFERENCE_PROFILE" }, modelLifecycle = new { status = "ACTIVE" } },
            new { modelArn = ArnOf(EmbeddingBedrockModel), modelId = EmbeddingBedrockModel, modelName = "Fake Embed", providerName = "Fake", inputModalities = new[] { "TEXT" }, outputModalities = new[] { "EMBEDDING" }, responseStreamingSupported = false, inferenceTypesSupported = new[] { "ON_DEMAND" }, modelLifecycle = new { status = "ACTIVE" } },
        ];

        // The API filters by the output modality only when the request names one.
        var modality = context.Request.Query["byOutputModality"].ToString();
        await context.Response.WriteAsJsonAsync(new
        {
            modelSummaries = models.Where(model => modality.Length == 0 || JsonSerializer.SerializeToElement(model).GetProperty("outputModalities").EnumerateArray().Any(m => m.GetString() == modality)),
        });
    }

    private async Task BedrockInferenceProfiles(HttpContext context)
    {
        Interlocked.Increment(ref _modelListCalls);
        if (await RefusedBedrockAsync(context))
            return;

        // The API takes "maxResults" from 1 to 1000, and it refuses any other value.
        if (context.Request.Query["maxResults"] is { Count: > 0 } max && int.Parse(max[0]!, System.Globalization.CultureInfo.InvariantCulture) is < 1 or > 1000)
        {
            await WriteBedrockErrorAsync(context, 400, "ValidationException", "1 validation error detected: Value at 'maxResults' failed to satisfy constraint: Member must have value less than or equal to 1000");
            return;
        }

        if (Behavior.Mode == FakeMode.ModelsWithNoEnd)
        {
            var id = $"us.page-model-{ModelListCalls}";
            await context.Response.WriteAsJsonAsync(new { inferenceProfileSummaries = new[] { ProfileBody(id, id, ModelId) }, nextToken = $"token-{ModelListCalls}" });
            return;
        }

        await context.Response.WriteAsJsonAsync(new
        {
            inferenceProfileSummaries = new[]
            {
                ProfileBody(SecondModelId, "US Fake Model Two", ProfileOnlyBedrockModel),
                ProfileBody(EmbeddingBedrockProfile, "US Fake Embed", EmbeddingBedrockModel),
            },
        });
    }

    private static object ProfileBody(string id, string name, string modelId) => new
    {
        inferenceProfileId = id,
        inferenceProfileName = name,
        inferenceProfileArn = $"arn:aws:bedrock:us-east-1:123456789012:inference-profile/{id}",
        models = new[] { new { modelArn = ArnOf(modelId) }, new { modelArn = ArnOf(modelId).Replace("us-east-1", "us-west-2", StringComparison.Ordinal) } },
        status = "ACTIVE",
        type = "SYSTEM_DEFINED",
    };

    private async Task BedrockConverseStream(HttpContext context)
    {
        var body = await ReadBodyAsync(context);
        Interlocked.Increment(ref _completionCalls);
        RequestBodies.Enqueue(body);
        if (await RefusedBedrockAsync(context))
            return;

        // An ID can be the ARN of an inference profile, whose last part is the ID of the profile.
        var modelId = Uri.UnescapeDataString(context.Request.RouteValues["modelId"]?.ToString() ?? string.Empty);
        if (modelId.StartsWith("arn:", StringComparison.Ordinal) && modelId.Contains(":inference-profile/", StringComparison.Ordinal))
            modelId = modelId[(modelId.LastIndexOf('/') + 1)..];
        if (modelId == ProfileOnlyBedrockModel)
        {
            await WriteBedrockErrorAsync(context, 400, "ValidationException", $"Invocation of model ID {modelId} with on-demand throughput isn't supported. Retry your request with the ID or ARN of an inference profile that contains this model.");
            return;
        }

        if (modelId is not (ModelId or SecondModelId))
        {
            await WriteBedrockErrorAsync(context, 400, "ValidationException", "The provided model identifier is invalid.");
            return;
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (root.EnumerateObject().Select(field => field.Name).FirstOrDefault(name => !ConverseFields.Contains(name)) is { } extra)
        {
            await WriteBedrockErrorAsync(context, 400, "ValidationException", $"Malformed input request: extraneous key [{extra}] is not permitted, please reformat your input and try again.");
            return;
        }

        if (root.TryGetProperty("inferenceConfig", out var config) && config.TryGetProperty("maxTokens", out var maxTokens) && maxTokens.GetInt64() > ModelMaxTokens)
        {
            await WriteBedrockErrorAsync(context, 400, "ValidationException", "The maximum tokens you requested exceeds the model limit.");
            return;
        }

        var text = UserTextOfBedrock(root);
        switch (Behavior.Mode)
        {
            case FakeMode.EchoError:
                await WriteBedrockErrorAsync(context, 400, "ValidationException", $"Cannot read this input: {text} with key {_apiKey}");
                return;
            case FakeMode.Status:
                await WriteBedrockErrorAsync(context, Behavior.Status, Behavior.Status == 429 ? "ThrottlingException" : "ServiceUnavailableException", $"The fake answers with this status while it reads: {text} with key {_apiKey}");
                return;
            case FakeMode.Redirect:
                context.Response.StatusCode = 307;
                context.Response.Headers.Location = $"{Address}/stolen";
                return;
            case FakeMode.Hold when Behavior.HoldOnly is null || text.Contains(Behavior.HoldOnly, StringComparison.Ordinal):
                await HoldAsync(context);
                break;
        }

        var stopReason = Behavior.Mode switch
        {
            FakeMode.Truncate => "max_tokens",
            FakeMode.Refusal => "guardrail_intervened",
            _ => "end_turn",
        };
        await WriteBedrockStreamAsync(context, ReplyFor(text), stopReason, text);
    }

    private async Task WriteBedrockStreamAsync(HttpContext context, string reply, string stopReason, string requestText)
    {
        context.Response.ContentType = EventStreamMediaType;
        await WriteFrameAsync(context, EventFrame("messageStart", new { role = "assistant", p = "abcdefgh" }));
        // The service can add a new type of event at any time, and a model can open with an empty delta.
        await WriteFrameAsync(context, EventFrame("newKindOfEvent", new { detail = "skip this" }));
        await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 0, delta = new { reasoningContent = new { text = "The fake thinks, and this is no part of the answer." } } }));
        await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 0, delta = new { reasoningContent = new { signature = "c2lnbmF0dXJl" } } }));
        await WriteFrameAsync(context, EventFrame("contentBlockStop", new { contentBlockIndex = 0 }));
        await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 1, delta = new { text = string.Empty } }));
        switch (Behavior.Mode)
        {
            case FakeMode.StallMidStream:
                await Task.Delay(Timeout.Infinite, context.RequestAborted);
                return;
            case FakeMode.MidStreamError:
                await WriteFrameAsync(context, Frame([(":message-type", "exception"), (":exception-type", "throttlingException"), (":content-type", "application/json")], JsonSerializer.Serialize(new { message = $"Stopped at: {requestText} with key {_apiKey}" })));
                return;
            case FakeMode.KeepAliveForever:
                while (true)
                {
                    await Task.Delay(Behavior.DelayMs, context.RequestAborted);
                    await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 1, delta = new { text = " " } }));
                    await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 0, delta = new { reasoningContent = new { text = "" } } }));
                }
            case FakeMode.Thinking:
                for (var thought = 0; thought < ThoughtsOfAModel; thought++)
                {
                    await Task.Delay(Behavior.DelayMs, context.RequestAborted);
                    await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 0, delta = new { reasoningContent = new { text = "hmm" } } }));
                }

                break;
        }

        foreach (var part in PartsOf(reply))
        {
            await WriteFrameAsync(context, EventFrame("contentBlockDelta", new { contentBlockIndex = 1, delta = new { text = part }, p = "abcd" }));
            if (Behavior.Mode == FakeMode.SlowWords)
                await Task.Delay(Behavior.DelayMs, context.RequestAborted);
        }

        if (Behavior.Mode == FakeMode.CutStream)
            return;

        await WriteFrameAsync(context, EventFrame("contentBlockStop", new { contentBlockIndex = 1 }));
        await WriteFrameAsync(context, EventFrame("messageStop", new { stopReason }));
        await WriteFrameAsync(context, EventFrame("metadata", new { usage = new { inputTokens = 7, outputTokens = 5, totalTokens = 12 }, metrics = new { latencyMs = 10 } }));
    }

    /// <summary>One event of the AWS event stream, as ConverseStream sends it.</summary>
    public static byte[] EventFrame(string eventType, object payload)
        => Frame([(":event-type", eventType), (":content-type", "application/json"), (":message-type", "event")], JsonSerializer.Serialize(payload));

    /// <summary>A frame with string headers and the payload bytes as they are, so a test can put a bad byte in them.</summary>
    public static byte[] Frame(IReadOnlyList<(string Name, string Value)> headers, string payload) => Frame(headers, Encoding.UTF8.GetBytes(payload));

    public static byte[] Frame(IReadOnlyList<(string Name, string Value)> headers, byte[] payload)
    {
        using var headerBytes = new MemoryStream();
        foreach (var (name, value) in headers)
        {
            var nameBytes = Encoding.UTF8.GetBytes(name);
            var valueBytes = Encoding.UTF8.GetBytes(value);
            headerBytes.WriteByte((byte)nameBytes.Length);
            headerBytes.Write(nameBytes);
            headerBytes.WriteByte(7);
            headerBytes.Write([(byte)(valueBytes.Length >> 8), (byte)valueBytes.Length]);
            headerBytes.Write(valueBytes);
        }

        var total = 12 + (int)headerBytes.Length + payload.Length + 4;
        var frame = new byte[total];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)total);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), (uint)headerBytes.Length);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(8), Crc32(frame.AsSpan(0, 8)));
        headerBytes.ToArray().CopyTo(frame, 12);
        payload.CopyTo(frame, 12 + (int)headerBytes.Length);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(total - 4), Crc32(frame.AsSpan(0, total - 4)));
        return frame;
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return ~crc;
    }

    private static async Task WriteFrameAsync(HttpContext context, byte[] frame)
    {
        await context.Response.Body.WriteAsync(frame, context.RequestAborted);
        await context.Response.Body.FlushAsync(context.RequestAborted);
    }

    private async Task<bool> RefusedBedrockAsync(HttpContext context)
    {
        if (context.Request.Headers.Authorization != $"Bearer {_apiKey}")
        {
            context.Response.StatusCode = 403;
            context.Response.Headers[ErrorTypeHeader] = "AccessDeniedException:http://internal.amazon.com/coral/com.amazon.coral.service/";
            await context.Response.WriteAsJsonAsync(new { Message = "Authentication failed: Please make sure your API Key is valid." });
            return true;
        }

        return false;
    }

    private static Task WriteBedrockErrorAsync(HttpContext context, int status, string type, string message)
    {
        context.Response.StatusCode = status;
        context.Response.Headers[ErrorTypeHeader] = $"{type}:http://internal.amazon.com/coral/com.amazon.bedrock/";
        return context.Response.WriteAsJsonAsync(new { message });
    }

    private static string UserTextOfBedrock(JsonElement root)
        => root.GetProperty("messages").EnumerateArray().First(m => m.GetProperty("role").GetString() == "user").GetProperty("content")[0].GetProperty("text").GetString()!;
}
