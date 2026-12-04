namespace Recall.Server.Domain.LifeDetails;

/// <summary>What the answer of a Cleanup says about the Life details of the person.</summary>
public abstract record LifeDetailReading
{
    private LifeDetailReading() { }

    /// <summary>
    /// A Cleanup on a device, or an answer with no list of changes. It keeps the open proposals of its Session (LD-10).
    /// NotAList is true when the answer held a value of "lifeDetailChanges" that is not a list, so that the Server can log it.
    /// </summary>
    public sealed record NotRead(bool NotAList = false) : LifeDetailReading;

    /// <summary>An answer with a list of changes. They replace the open proposals of its Session (LD-10).</summary>
    public sealed record Read(IReadOnlyList<ProposedChange> Changes) : LifeDetailReading;
}
