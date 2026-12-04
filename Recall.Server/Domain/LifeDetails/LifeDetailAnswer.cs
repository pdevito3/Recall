namespace Recall.Server.Domain.LifeDetails;

using System.Text.Json;

public static class LifeDetailAnswer
{
    public const int MaxChanges = 10;

    /// <summary>A model can put words around the object, so this reads from the first brace to the last one.</summary>
    public static IReadOnlyList<ProposedChange>? Parse(string modelText, IReadOnlyList<string> detailIdsInPrompt)
    {
        var start = modelText.IndexOf('{');
        var end = modelText.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;

        try
        {
            using var answer = JsonDocument.Parse(modelText[start..(end + 1)]);
            return answer.RootElement.ValueKind == JsonValueKind.Object
                && answer.RootElement.TryGetProperty("lifeDetailChanges", out var changes) && changes.ValueKind == JsonValueKind.Array
                    ? ChangesOf(changes, detailIdsInPrompt)
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The proposals are an extra of a Cleanup, so an answer with no list of changes still completes it, as a Cleanup that did
    /// not read the Life details (LD-8, LD-10).
    /// </summary>
    public static LifeDetailReading CleanupReadingOf(JsonElement changes, IReadOnlyList<string> detailIdsInPrompt) => changes.ValueKind switch
    {
        JsonValueKind.Array => new LifeDetailReading.Read(ChangesOf(changes, detailIdsInPrompt)),
        JsonValueKind.Undefined => new LifeDetailReading.NotRead(),
        _ => new LifeDetailReading.NotRead(NotAList: true),
    };

    private static List<ProposedChange> ChangesOf(JsonElement list, IReadOnlyList<string> detailIdsInPrompt)
    {
        return list.EnumerateArray()
            .Select(item => ChangeOf(item, detailIdsInPrompt))
            .OfType<ProposedChange>()
            .Take(MaxChanges)
            .ToList();
    }

    private static ProposedChange? ChangeOf(JsonElement item, IReadOnlyList<string> detailIdsInPrompt)
    {
        if (item.ValueKind != JsonValueKind.Object)
            return null;

        var kind = StringOf(item, "change");
        var text = LifeDetailText.TryOf(StringOf(item, "text"));
        var target = item.TryGetProperty("detail", out var number) && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var n) && n >= 1 && n <= detailIdsInPrompt.Count
                ? detailIdsInPrompt[n - 1]
                : null;

        return kind?.ToLowerInvariant() switch
        {
            "add" when text is not null => new ProposedChange.Add(text),
            "change" when target is not null && text is not null => new ProposedChange.Change(target, text),
            "remove" when target is not null => new ProposedChange.Remove(target),
            _ => null,
        };
    }

    private static string? StringOf(JsonElement item, string name)
        => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
