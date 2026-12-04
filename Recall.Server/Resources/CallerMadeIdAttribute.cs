namespace Recall.Server.Resources;

/// <summary>
/// Marks the <c>Id</c> of a create DTO whose caller makes the ID of the new record: a device that makes the ID so that a
/// repeat create returns the same record, or a name that is the ID in a URL. Other request DTOs take no <c>Id</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class CallerMadeIdAttribute : Attribute;
