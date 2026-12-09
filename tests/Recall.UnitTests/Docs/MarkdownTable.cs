namespace Recall.UnitTests.Docs;

using System.Text.RegularExpressions;

public static partial class MarkdownTable
{
    /// <summary>The cells of a row of a GitHub table. A <c>\|</c> is a <c>|</c> in the text of a cell, not a border.</summary>
    public static List<string> CellsOf(string row)
    {
        var inner = row.Trim();
        if (inner.StartsWith('|'))
            inner = inner[1..];
        if (inner.EndsWith('|') && !inner.EndsWith(@"\|", StringComparison.Ordinal))
            inner = inner[..^1];

        return CellBorder().Split(inner).Select(cell => cell.Replace(@"\|", "|", StringComparison.Ordinal).Trim()).ToList();
    }

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellBorder();
}
