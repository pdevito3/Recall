namespace Recall.Server.Domain.LifeDetails.Dtos;

using Resources;

public sealed record LifeDetailForCreationDto
{
    [RequiredField]
    [SchemaMaxLength(typeof(LifeDetailText), nameof(LifeDetailText.MaxLength))]
    public string Text { get; init; } = default!;
}
