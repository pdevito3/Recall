namespace Recall.Server.Domain.ConnectedApps.Dtos;

using Resources;

/// <summary>An app that may sign in to Recall with OAuth (OA-2).</summary>
public sealed record ConnectedAppDto
{
    public string ClientId { get; init; } = default!;
    public string Name { get; init; } = default!;
    public IReadOnlyList<string> RedirectUris { get; init; } = [];
    public DateTimeOffset CreatedAt { get; init; }
    public uint Version { get; init; }

    public static ConnectedAppDto Of(ConnectedApp app) => new()
    {
        ClientId = app.ClientId, Name = app.Name, RedirectUris = app.RedirectUriList, CreatedAt = app.CreatedAt, Version = app.Version,
    };
}

/// <summary>An app that Recall knows how to set up (OA-10). An Admin adds it with these values.</summary>
public sealed record ConnectedAppPresetDto
{
    /// <summary>The key of the preset, for the instructions that the settings page shows.</summary>
    public string Id { get; init; } = default!;
    public string Name { get; init; } = default!;
    public string ClientId { get; init; } = default!;
    public IReadOnlyList<string> RedirectUris { get; init; } = [];
}

public sealed record ConnectedAppListDto
{
    public IReadOnlyList<ConnectedAppDto> Items { get; init; } = [];
    public IReadOnlyList<ConnectedAppPresetDto> Presets { get; init; } = [];

    /// <summary>The URL of the MCP endpoint, from the origin that an app sees, to give the app.</summary>
    public string McpUrl { get; init; } = default!;
}

public sealed record ConnectedAppForCreationDto
{
    /// <summary>The client ID that the app sends: letters, digits, dots, dashes, or underscores. It cannot change.</summary>
    [CallerMadeId]
    [RequiredField]
    [SchemaMaxLength(typeof(ConnectedApp), nameof(ConnectedApp.ClientIdMaxLength))]
    public string ClientId { get; init; } = default!;
    [RequiredField]
    [SchemaMaxLength(typeof(ConnectedApp), nameof(ConnectedApp.NameMaxLength))]
    public string Name { get; init; } = default!;

    /// <summary>Each redirect URI of the app. A loopback URI matches on any port.</summary>
    [SchemaMaxLength(typeof(ConnectedApp), nameof(ConnectedApp.RedirectUriMaxLength))]
    public required IReadOnlyList<string> RedirectUris { get; init; }
}

public sealed record ConnectedAppForUpdateDto
{
    [RequiredField]
    [SchemaMaxLength(typeof(ConnectedApp), nameof(ConnectedApp.NameMaxLength))]
    public string Name { get; init; } = default!;
    [SchemaMaxLength(typeof(ConnectedApp), nameof(ConnectedApp.RedirectUriMaxLength))]
    public required IReadOnlyList<string> RedirectUris { get; init; }
    public required uint Version { get; init; }
}
