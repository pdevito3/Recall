namespace Recall.Server.Domain.Sessions.Cleanup;

using System.Text.Json;
using System.Text.Json.Serialization;
using Databases;
using LifeDetails;
using Metadata;

/// <summary>What a model or a device gives as the result of a Cleanup, after its checks.</summary>
public sealed partial class CleanupOutput
{
    private const int MaxSuggestions = 10;

    private CleanupOutput(string cleanedMarkdown, string synopsis, IReadOnlyList<string> topics, IReadOnlyList<string> people, IReadOnlyList<string> moods, LifeDetailReading lifeDetails)
    {
        CleanedMarkdown = cleanedMarkdown;
        Synopsis = synopsis;
        TopicSuggestions = topics;
        PersonNames = people;
        MoodSuggestions = moods;
        LifeDetails = lifeDetails;
    }

    [Sensitive] public string CleanedMarkdown { get; }

    [Sensitive] public string Synopsis { get; }

    [Sensitive] public IReadOnlyList<string> TopicSuggestions { get; }

    [Sensitive] public IReadOnlyList<string> PersonNames { get; }

    public IReadOnlyList<string> MoodSuggestions { get; }

    public LifeDetailReading LifeDetails { get; }

    private sealed record Wire(string? CleanedMarkdown, string? Synopsis, string[]? TopicSuggestions, string[]? PeopleProposal, string[]? MoodSuggestions, JsonElement LifeDetailChanges);

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(Wire))]
    private sealed partial class WireJson : JsonSerializerContext;

    /// <summary>
    /// Null when the words are not usable. An answer with no list of "lifeDetailChanges" proposes no change (LD-8). A model can
    /// put words around the object, so this reads from the first brace to the last one. Each list loses each hidden character,
    /// and drops a value that the app cannot store, a value that is blank or too long, and a Mood outside the list of the app.
    /// </summary>
    public static CleanupOutput? Parse(string modelText, IReadOnlyList<string> lifeDetailIdsInPrompt)
    {
        var start = modelText.IndexOf('{');
        var end = modelText.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;

        try
        {
            return JsonSerializer.Deserialize(modelText[start..(end + 1)], WireJson.Default.Wire) is { } wire
                ? Checked(wire.CleanedMarkdown, wire.Synopsis, wire.TopicSuggestions, wire.PeopleProposal, wire.MoodSuggestions,
                    LifeDetailAnswer.CleanupReadingOf(wire.LifeDetailChanges, lifeDetailIdsInPrompt))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static CleanupOutput? Checked(
        string? cleanedMarkdown, string? synopsis, IEnumerable<string?>? topics, IEnumerable<string?>? people, IEnumerable<string?>? moods,
        LifeDetailReading lifeDetails)
    {
        if (cleanedMarkdown is null || string.IsNullOrWhiteSpace(cleanedMarkdown) || cleanedMarkdown.Length > Session.DraftMaxLength || !StorableText.CanStore(cleanedMarkdown))
            return null;

        var recap = VisibleText.Without(synopsis ?? string.Empty).Trim();
        if (recap.Length > Session.SynopsisMaxLength || !StorableText.CanStore(recap))
            return null;

        return new CleanupOutput(
            cleanedMarkdown,
            recap,
            Values(topics, Session.MetadataValueMaxLength),
            Values(people, People.Person.LabelMaxLength),
            Values(moods, Session.MetadataValueMaxLength).Where(Mood.IsKnown).Select(Mood.Canonical).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            lifeDetails);
    }

    private static List<string> Values(IEnumerable<string?>? values, int maxLength) => (values ?? [])
        .Where(value => value is not null && StorableText.CanStore(value))
        .Select(value => VisibleText.OneLine(value!))
        .Where(value => value.Length > 0 && value.Length <= maxLength)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(MaxSuggestions)
        .ToList();
}
