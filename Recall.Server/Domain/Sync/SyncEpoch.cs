namespace Recall.Server.Domain.Sync;

using System.Security.Cryptography;

/// <summary>
/// One start of the server. A restore copies an older data file back, so the feed sequences after the backup come again with
/// other rows, and the versions move back. The rows of the starts after the backup are gone, so a cursor that names the token of
/// such a start gets 422 (SES-17).
/// </summary>
[NotAudited("Only the start of the server writes it. A row holds a random token and no business data.")]
public class SyncEpoch
{
    public const int TokenLength = 16;

    public long Number { get; private set; }

    public string Token { get; private set; } = default!;

    public static SyncEpoch Draw() => new() { Token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenLength / 2)) };

    public static bool IsToken(string text) => text.Length == TokenLength && text.All(char.IsAsciiHexDigitLower);

    private SyncEpoch()
    {
    }
}
