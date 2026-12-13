namespace Recall.Server.Resources.Entrypoints.Mcp;

using System.Text.Json;
using Auth;
using Jobs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Net.Http.Headers;
using ModelContextProtocol;
using ModelContextProtocol.Authentication;

/// <summary>The origin of the MCP resources and of the authorization server of Recall: <c>Mcp:PublicOrigin</c>, else the origin of the request.</summary>
public sealed record McpPublicOrigin(string? Configured)
{
    public string Of(HttpRequest request) => Configured ?? AuthRoutes.OriginOf(request);
}

/// <summary>
/// OAuth 2.0 Protected Resource Metadata (RFC 9728) for <c>/mcp</c> and <c>/backwave-mcp</c> (OA-1). Recall is the first authorization
/// server, and <c>Auth:Authority</c> the second when it is set.
/// </summary>
/// <remarks>
/// The MCP SDK has an authentication scheme that does this, but it writes its own Bearer challenge with no error, and
/// its document endpoint takes the resource from the request. Thus each handler keeps its challenge, and this code adds
/// the parameter to it.
/// </remarks>
public static class McpResourceMetadata
{
    public const string PublicOriginKey = "Mcp:PublicOrigin";

    private const string WellKnown = "/.well-known/oauth-protected-resource";

    /// <summary>The path of the document of <c>/mcp</c>. RFC 9728 section 3.1 puts the well-known segment before the path of the resource.</summary>
    public const string Path = WellKnown + EntrypointRegistration.McpPath;

    public const string JobPath = WellKnown + JobMcp.Path;

    public static IServiceCollection AddMcpResourceMetadata(this IServiceCollection services, IConfiguration configuration)
    {
        var configured = configuration[PublicOriginKey];
        services.TryAddSingleton(new McpPublicOrigin(string.IsNullOrWhiteSpace(configured) ? null : ParsePublicOrigin(configured)));
        return services;
    }

    /// <summary>Adds the parameter to the challenge of the JWT bearer handler. <see cref="AppSessionHandler"/> adds it to its own.</summary>
    public static IServiceCollection AddResourceMetadataToJwtChallenge(this IServiceCollection services)
        => services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            var challenge = options.Events.OnChallenge;
            options.Events.OnChallenge = async context =>
            {
                await challenge(context);
                if (context.Handled || ChallengeFor(context.Request, context.Error, context.ErrorDescription, context.ErrorUri) is not { } header)
                    return;

                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers[HeaderNames.WWWAuthenticate] = header;
            };
        });

    public static void MapMcpResourceMetadata(this IEndpointRouteBuilder endpoints)
    {
        var configuration = endpoints.ServiceProvider.GetRequiredService<IConfiguration>();
        var authority = AuthRegistration.JwtIsOn(configuration) ? configuration["Auth:Authority"] : null;
        List<string>? scopes = authority is null ? null : [.. ApiScopes.FromConfiguration(configuration).Keys];
        endpoints.MapGet(Path, (HttpRequest request, McpPublicOrigin origin) => DocumentOf(origin.Of(request), EntrypointRegistration.McpPath, authority, scopes))
            .AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet(JobPath, (HttpRequest request, McpPublicOrigin origin) => DocumentOf(origin.Of(request), JobMcp.Path, authority, scopes))
            .AllowAnonymous().ExcludeFromDescription();
    }

    private static IResult DocumentOf(string origin, string resourcePath, string? authority, List<string>? scopes)
    {
        var document = new ProtectedResourceMetadata
        {
            Resource = origin + resourcePath,
            AuthorizationServers = authority is null ? [origin] : [origin, authority],
            ScopesSupported = scopes ?? [],
        };
        var json = JsonSerializer.Serialize(document, McpJsonUtilities.DefaultOptions.GetTypeInfo<ProtectedResourceMetadata>());
        return Results.Text(json, "application/json");
    }

    public static string ParsePublicOrigin(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"{PublicOriginKey} configuration is required.");

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            // RFC 9728 section 1.2: the resource uses https. Plain http is only for a loopback host in development.
            || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            || uri.AbsolutePath != "/"
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || uri.UserInfo.Length > 0)
        {
            throw new InvalidOperationException(
                $"{PublicOriginKey} must be an https origin (http only for a loopback host) with no path, query, fragment, or user info, for example https://api.example.com. The value is '{value}'.");
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>The challenge of a 401 from <c>/mcp</c> or <c>/backwave-mcp</c>, with the URL of its metadata, or null for another path.</summary>
    public static string? ChallengeFor(HttpRequest request, string? error, string? errorDescription, string? errorUri)
    {
        var resourcePath = request.Path.StartsWithSegments(EntrypointRegistration.McpPath) ? EntrypointRegistration.McpPath
            : JobMcp.Serves(request.Path) ? JobMcp.Path
            : null;
        if (resourcePath is null)
            return null;

        var origin = request.HttpContext.RequestServices.GetRequiredService<McpPublicOrigin>().Of(request);
        return Challenge(origin + WellKnown + resourcePath, error, errorDescription, errorUri);
    }

    public static string Challenge(string metadataUrl, string? error, string? errorDescription, string? errorUri)
    {
        var challenge = $"{JwtBearerDefaults.AuthenticationScheme} resource_metadata=\"{metadataUrl}\"";
        if (!string.IsNullOrEmpty(error))
            challenge += $", error=\"{error}\"";
        if (!string.IsNullOrEmpty(errorDescription))
            challenge += $", error_description=\"{errorDescription.Replace("\"", "'")}\"";
        if (!string.IsNullOrEmpty(errorUri))
            challenge += $", error_uri=\"{errorUri}\"";
        return challenge;
    }
}
