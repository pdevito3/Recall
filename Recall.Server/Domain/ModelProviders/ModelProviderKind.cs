namespace Recall.Server.Domain.ModelProviders;

public enum ModelProviderKind
{
    Anthropic = 0,
    OpenAiCompatible = 1,

    /// <summary>Amazon Bedrock through ConverseStream, with a Bedrock API key. Its base URL is the runtime endpoint of a region.</summary>
    Bedrock = 2,
}

public static class ModelProviderKinds
{
    /// <summary>
    /// The Anthropic Messages API takes text, images, and documents, and no audio. An OpenAI-compatible provider can serve
    /// <c>POST {base}/audio/transcriptions</c>, as OpenAI, Groq, and local speech servers do. Read on 7 November 2026. Bedrock has
    /// no route of transcriptions: Converse is a chat, and its speech model Nova Sonic speaks only over a two-way stream that an
    /// API key cannot open. Read on 13 December 2026.
    /// </summary>
    public static bool TakesAudio(this ModelProviderKind kind) => kind == ModelProviderKind.OpenAiCompatible;

    /// <summary>Only Anthropic has one address for each account. A compatible server and a region of Bedrock need their own.</summary>
    public static bool NeedsBaseUrl(this ModelProviderKind kind) => kind != ModelProviderKind.Anthropic;

    /// <summary>A local compatible server can take no key. Anthropic and Bedrock refuse each call with none.</summary>
    public static bool NeedsKey(this ModelProviderKind kind) => kind != ModelProviderKind.OpenAiCompatible;
}
