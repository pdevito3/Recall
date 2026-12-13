namespace Recall.Server.Domain.LifeDetails;

using Databases;
using Exceptions;

public sealed record LifeDetailText
{
    public const int MaxLength = 500;

    private LifeDetailText(string value) => Value = value;

    [Sensitive] public string Value { get; }

    public static LifeDetailText Of(string? words, string field)
        => ProblemOf(words) is { } problem ? throw new ValidationException(field, problem) : new LifeDetailText(words!.Trim());

    public static LifeDetailText? TryOf(string? words) => ProblemOf(words) is null ? new LifeDetailText(words!.Trim()) : null;

    internal static LifeDetailText Stored(string value) => new(value);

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
