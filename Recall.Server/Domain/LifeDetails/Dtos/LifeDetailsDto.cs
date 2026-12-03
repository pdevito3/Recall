namespace Recall.Server.Domain.LifeDetails.Dtos;

/// <summary>Each Life detail of the caller, oldest first, and each open proposal, oldest first.</summary>
public sealed record LifeDetailsDto
{
    public IReadOnlyList<LifeDetailDto> Details { get; init; } = [];
    public IReadOnlyList<LifeDetailProposalDto> Proposals { get; init; } = [];
}
