namespace Recall.Server.Domain.LifeDetails;

/// <summary>What the answer of a Cleanup says about the Life details of the person.</summary>
public abstract record LifeDetailReading
{
    private LifeDetailReading() { }

    /// <summary>A Cleanup on a device. It never read the Life details, so it keeps the open proposals of its Session.</summary>
    public sealed record NotRead : LifeDetailReading;

    /// <summary>
    /// A Cleanup that read the Life details. Its changes replace the open proposals of its Session (LD-10). NotAList is true
    /// when the answer held a value of "lifeDetailChanges" that is not a list, which gives no changes (LD-8).
    /// </summary>
    public sealed record Read(IReadOnlyList<ProposedChange> Changes, bool NotAList = false) : LifeDetailReading;
}
