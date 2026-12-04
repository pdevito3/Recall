namespace Recall.Server.Domain.LifeDetails;

using Exceptions;

public class LifeDetail : BaseEntity, ITenantable, IJournalOwned
{
    public const string IdPrefix = "lfd";

    public const int MaxCount = 100;

    public const string TextField = "text";

    public static readonly string TooManyMessage = $"You can keep up to {MaxCount} life details. Delete one, then add this one.";

    [NotSensitive] public string TenantId { get; private set; } = default!;

    [NotSensitive] public string UserId { get; private set; } = default!;

    [Sensitive] public string Text { get; private set; } = default!;

    public static LifeDetail Create(string tenantId, string userId, LifeDetailText text, int heldCount, string? id = null)
    {
        ValidationException.Must(heldCount < MaxCount, TextField, TooManyMessage);
        var detail = new LifeDetail { TenantId = tenantId, UserId = userId, Text = text.Value };
        if (id is not null)
            detail.SetId(id);
        return detail;
    }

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

    internal void Take(LifeDetailText text) => Text = text.Value;

    protected LifeDetail() : base(IdPrefix) { }
}
