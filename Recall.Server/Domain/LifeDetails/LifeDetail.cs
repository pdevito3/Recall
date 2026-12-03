namespace Recall.Server.Domain.LifeDetails;

using Exceptions;

/// <summary>One fact of the life of a User, in their words. Cleanup and Summaries read it as context.</summary>
public class LifeDetail : BaseEntity, ITenantable, IJournalOwned
{
    public const string IdPrefix = "lfd";

    /// <summary>LD-3: the context of a model call stays small.</summary>
    public const int MaxCount = 100;

    public const string TextField = "text";

    public static readonly string TooManyMessage = $"You can keep up to {MaxCount} life details. Delete one, then add this one.";

    [NotSensitive] public string TenantId { get; private set; } = default!;

    [NotSensitive] public string UserId { get; private set; } = default!;

    [Sensitive] public string Text { get; private set; } = default!;

    /// <summary>A new fact. <c>heldCount</c> is the count of the Life details that the User keeps now, read in the lock of their Life details.</summary>
    public static LifeDetail Create(string tenantId, string userId, LifeDetailText text, int heldCount, string? id = null)
    {
        ValidationException.Must(heldCount < MaxCount, TextField, TooManyMessage);
        var detail = new LifeDetail { TenantId = tenantId, UserId = userId, Text = text.Value };
        if (id is not null)
            detail.SetId(id);
        return detail;
    }

    /// <summary>An edit on the Life details page, from the version that the User saw.</summary>
    public void Rewrite(LifeDetailText text, uint version)
    {
        GuardVersion(version);
        Text = text.Value;
    }

    public void GuardDelete(uint? ifVersion)
    {
        if (ifVersion is { } version)
            GuardVersion(version);
    }

    /// <summary>The accept of a <see cref="ProposedChange.Change"/>. The User chose the words, so no version applies.</summary>
    internal void Take(LifeDetailText text) => Text = text.Value;

    protected LifeDetail() : base(IdPrefix) { }
}
