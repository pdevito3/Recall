namespace Recall.Server.Domain.LifeDetails.Dtos;

public sealed record LifeDetailProposalDto
{
    public string Id { get; init; } = default!;

    [EnumNames<LifeDetailProposalKind>]
    public string Kind { get; init; } = default!;

    /// <summary>The Life detail that a <c>Change</c> or a <c>Remove</c> is about. Null for an <c>Add</c>.</summary>
    public string? TargetId { get; init; }

    /// <summary>The words of the target as of the read, so the page shows what the proposal changes. A Sync client reads the target from its synced Life details. Null for an <c>Add</c>.</summary>
    public string? TargetText { get; init; }

    /// <summary>The proposed words of an <c>Add</c> or a <c>Change</c>. Null for a <c>Remove</c>.</summary>
    public string? Text { get; init; }

    /// <summary>The Session that the Cleanup read. Null for an update on the Life details page.</summary>
    public string? SourceSessionId { get; init; }

    /// <summary>The Journaling day of the source Session.</summary>
    public DateOnly? SourceJournalingDay { get; init; }
}
