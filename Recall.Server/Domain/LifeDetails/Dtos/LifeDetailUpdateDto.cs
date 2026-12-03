namespace Recall.Server.Domain.LifeDetails.Dtos;

/// <summary>The proposals that an update made. It is empty when the words state nothing that is new.</summary>
public sealed record LifeDetailUpdateDto
{
    public IReadOnlyList<LifeDetailProposalDto> Proposals { get; init; } = [];
}
