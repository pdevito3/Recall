namespace Recall.Server.Resources.Entrypoints.Auth;

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// The JSON metadata of the auth answers. <see cref="Http"/> uses the encoder of the ASP.NET Core HTTP JSON options, so
/// each body stays the same as a write with those options.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(AuthEndpoints.StatusAnswer))]
[JsonSerializable(typeof(AuthEndpoints.MeAnswer))]
[JsonSerializable(typeof(AuthEndpoints.TokenAnswer))]
[JsonSerializable(typeof(AuthEndpoints.TokenErrorAnswer))]
[JsonSerializable(typeof(AuthEndpoints.LogoutAnswer))]
[JsonSerializable(typeof(OidcEndpoints.LinkAnswer))]
[JsonSerializable(typeof(OidcEndpoints.ProviderDownAnswer))]
[JsonSerializable(typeof(OAuthEndpoints.AuthorizationServerMetadata))]
internal sealed partial class AuthJson : JsonSerializerContext
{
    public static AuthJson Http { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
