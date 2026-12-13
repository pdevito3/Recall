namespace Recall.Server.Domain.Sync;

using System.Globalization;
using Exceptions;

/// <summary>
/// The sequence of the last change that a pull gave, and the <see cref="SyncEpoch"/> token of that sequence. A cursor from before
/// this release has no token.
/// </summary>
public readonly record struct SyncCursor(long Sequence, string? Epoch)
{
    public static readonly SyncCursor Start = new(0, null);

    public static SyncCursor Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return Start;

        var parts = text.Split('.');
        return parts.Length <= 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
            && (parts.Length == 1 || parts[1].Length is > 0 and <= SyncEpoch.TokenLength)
                ? new SyncCursor(sequence, parts.Length == 2 ? parts[1] : null)
                : throw new QueryInputException("cursor", "The cursor is not valid. Send the cursor of the page before.");
    }

    public string Text => Epoch is null
        ? Sequence.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{Sequence}.{Epoch}");
}
