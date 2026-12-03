namespace Recall.Server.Domain.LifeDetails.Dtos;

using Resources;

public sealed record LifeDetailUpdateForCreationDto
{
    /// <summary>What changed, in the words of the User.</summary>
    [RequiredField]
    [SchemaMaxLength(typeof(LifeDetailPrompt), nameof(LifeDetailPrompt.UpdateWordsMaxLength))]
    public string Words { get; init; } = default!;
}
