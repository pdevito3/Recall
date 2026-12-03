namespace Recall.Server.Domain.LifeDetails;

using System.Text.Json;

/// <summary>
/// Reads the changes that a model gives as <c>lifeDetailChanges</c>. A change names a Life detail by its number in the
/// prompt, and the IDs in the order of the prompt turn the number into a target. Each change that does not fit is
/// dropped: an unknown kind, a number that the prompt did not give, or words that a Life detail cannot hold.
/// </summary>
public static class LifeDetailAnswer
{
    public const int MaxChanges = 10;

    /// <summary>
    /// The changes of an answer whose object has only <c>lifeDetailChanges</c>, or null when the words hold no object. A model
    /// can put words around the object, so this reads from the first brace to the last one.
    /// </summary>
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
                ? ChangesOf(answer.RootElement.TryGetProperty("lifeDetailChanges", out var changes) ? changes : null, detailIdsInPrompt)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IReadOnlyList<ProposedChange> ChangesOf(JsonElement? changes, IReadOnlyList<string> detailIdsInPrompt)
    {
        if (changes is not { ValueKind: JsonValueKind.Array } list)
            return [];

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
