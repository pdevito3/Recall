namespace Recall.Server.Domain.Sessions.Dtos;

using Resources;

public sealed record WaitingCleanupApplyDto
{
    /// <summary>The Cleaned Revision that holds the waiting result, from <c>waitingCleanupRevision</c> of the Session.</summary>
    [SchemaMinimum(typeof(DraftSlot), nameof(DraftSlot.FirstRevision))]
    public required int Revision { get; init; }

    /// <summary>The number of the Cleaned Draft that the person read.</summary>
    [SchemaMinimum(typeof(DraftSlot), nameof(DraftSlot.NoRevision))]
    public required int BaseCleanedRevision { get; init; }
}
