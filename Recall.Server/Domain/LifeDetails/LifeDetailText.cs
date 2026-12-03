namespace Recall.Server.Domain.LifeDetails;

using Databases;
using Exceptions;

/// <summary>The words of one fact: 1 to <see cref="MaxLength"/> characters after a trim (LD-2).</summary>
public sealed record LifeDetailText
{
    public const int MaxLength = 500;

    private LifeDetailText(string value) => Value = value;

    public string Value { get; }

    /// <summary>Throws a 422 on <paramref name="field"/> when the words do not fit.</summary>
    public static LifeDetailText Of(string? words, string field)
        => ProblemOf(words) is { } problem ? throw new ValidationException(field, problem) : new LifeDetailText(words!.Trim());

    /// <summary>Null when the words do not fit, for the words of a model, which a check drops and does not refuse.</summary>
    public static LifeDetailText? TryOf(string? words) => ProblemOf(words) is null ? new LifeDetailText(words!.Trim()) : null;

    /// <summary>Words that a check passed before they were stored.</summary>
    internal static LifeDetailText Stored(string value) => new(value);

    /// <summary>LD-9: the same fact, in any case and with any spaces at the ends.</summary>
    public bool IsSameFactAs(string other) => string.Equals(Value, other.Trim(), StringComparison.OrdinalIgnoreCase);

    public override string ToString() => nameof(LifeDetailText);

    private static string? ProblemOf(string? words)
    {
        if (string.IsNullOrWhiteSpace(words))
            return "Please write the life detail.";
        var value = words.Trim();
        if (value.EnumerateRunes().Count() > MaxLength)
            return $"A life detail must not have more than {MaxLength} characters.";
        return StorableText.CanStore(value) ? null : "A life detail has a character that is not allowed.";
    }
}
