namespace Recall.Server.Domain;

using System.Text.Json.Serialization;
using Resources;

/// <summary>The version that the caller read, sent with a command that runs again when raced.</summary>
[JsonConverter(typeof(SeenVersionConverter))]
public readonly record struct SeenVersion
{
    private SeenVersion(uint value) => Value = value;

    internal uint Value { get; }

    public static implicit operator SeenVersion(uint value) => new(value);

    public bool Matches(uint current) => Value == current;
}
