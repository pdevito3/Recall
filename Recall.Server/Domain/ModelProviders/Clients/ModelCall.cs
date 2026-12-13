namespace Recall.Server.Domain.ModelProviders.Clients;

/// <summary>
/// One call to a model provider, in the names of the OpenTelemetry gen_ai conventions. It holds no key and no text, so each
/// value can go to a span and a metric.
/// </summary>
public sealed record ModelCall(string Operation, ModelProviderKind Kind, string? Model, string? ServerAddress, int? ServerPort)
{
    /// <summary>A completion of a Cleanup or a Summary.</summary>
    public const string Chat = "chat";

    /// <summary>One part of the audio of a Recording. The conventions have no name for a transcription.</summary>
    public const string Transcription = "transcription";

    /// <summary>The model list of the test button. The conventions have no name for it.</summary>
    public const string ListModels = "list_models";

    public static ModelCall Of(string operation, ModelEndpoint endpoint, string? model)
    {
        var server = Uri.TryCreate(endpoint.BaseUrl ?? (endpoint.Kind == ModelProviderKind.Anthropic ? AnthropicModelClient.DefaultBaseUrl : null), UriKind.Absolute, out var uri) ? uri : null;
        return new ModelCall(operation, endpoint.Kind, model, server?.Host, server?.Port);
    }

    /// <summary>The conventions name the API that a client speaks, so a server that speaks the API of OpenAI is <c>openai</c>.</summary>
    public string ProviderName => Kind switch
    {
        ModelProviderKind.Anthropic => "anthropic",
        ModelProviderKind.OpenAiCompatible => "openai",
        ModelProviderKind.Bedrock => "aws.bedrock",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };

    public string SpanName => Model is null ? Operation : $"{Operation} {Model}";
}
