namespace Recall.Server.Domain.LifeDetails.Dtos;

using Resources;

public sealed record LifeDetailForUpdateDto
{
    [RequiredField]
    [SchemaMaxLength(typeof(LifeDetailText), nameof(LifeDetailText.MaxLength))]
    public string Text { get; init; } = default!;
    public required uint Version { get; init; }
}
