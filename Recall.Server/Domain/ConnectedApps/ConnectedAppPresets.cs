namespace Recall.Server.Domain.ConnectedApps;

using Dtos;

/// <summary>
/// The apps that an Admin can add with one click (OA-10). The spec cites the docs of each redirect URI. A loopback URI matches on any port,
/// so an app that picks a free port at each sign-in needs no fixed port.
/// </summary>
public static class ConnectedAppPresets
{
    public static IReadOnlyList<ConnectedAppPresetDto> All { get; } =
    [
        new()
        {
            // Claude Code on a loopback port, and the hosted Claude apps (claude.ai, Desktop, and mobile) on the callback of claude.ai.
            Id = "claude", Name = "Claude", ClientId = "claude",
            RedirectUris = ["http://localhost/callback", "http://127.0.0.1/callback", "https://claude.ai/api/mcp/auth_callback"],
        },
        new()
        {
            // The CLI and the IDE extension. Recall gives iss, so Codex uses this path and no callback ID.
            Id = "codex", Name = "OpenAI Codex", ClientId = "codex",
            RedirectUris = ["http://127.0.0.1/callback"],
        },
        new()
        {
            // The loopback flow on a desktop, and the vscode.dev flow in a remote window.
            Id = "vscode", Name = "GitHub Copilot (VS Code)", ClientId = "vscode",
            RedirectUris = ["http://127.0.0.1/", "https://vscode.dev/redirect", "https://insiders.vscode.dev/redirect"],
        },
    ];
}
