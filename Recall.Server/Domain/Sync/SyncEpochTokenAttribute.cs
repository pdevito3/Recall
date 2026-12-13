namespace Recall.Server.Domain.Sync;

using System.ComponentModel.DataAnnotations;

/// <summary>A request field that is null or a token of <see cref="SyncEpoch"/>. Any other value, also an empty string, gives 400.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SyncEpochTokenAttribute() : ValidationAttribute("The {0} field must be a value that the server gave.")
{
    public override bool IsValid(object? value) => value is null || (value is string text && SyncEpoch.IsToken(text));
}
