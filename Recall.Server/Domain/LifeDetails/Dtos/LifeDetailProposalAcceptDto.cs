namespace Recall.Server.Domain.LifeDetails.Dtos;

using Resources;

public sealed record LifeDetailProposalAcceptDto
{
    /// <summary>The words of an <c>Add</c> or a <c>Change</c> after the edit of the User, or null to keep the proposed words.</summary>
    [SchemaMaxLength(typeof(LifeDetailText), nameof(LifeDetailText.MaxLength))]
    public string? Text { get; init; }
}
