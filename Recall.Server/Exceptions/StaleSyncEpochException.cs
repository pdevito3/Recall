namespace Recall.Server.Exceptions;

/// <summary>
/// The base of a save came from a start of the server that a restore dropped. A restore moves the versions back, so the version
/// of the base can match again, and only the epoch shows that the base is stale (SES-17). It gives the 409 of a stale version.
/// </summary>
public sealed class StaleSyncEpochException() : Exception(RestoredMessage)
{
    public const string Field = "syncEpoch";
    public const string RestoredMessage = "Recall was restored from a backup after these settings loaded. Reload them, then make your change again.";
}
