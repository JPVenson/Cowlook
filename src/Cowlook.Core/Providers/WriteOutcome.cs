namespace Cowlook.Core.Providers;

public enum WriteOutcome
{
    /// <summary>
    /// The write took effect. The result holds the state read back from the server, or nothing after a deletion.
    /// </summary>
    Applied,

    /// <summary>The object changed since it was read. Nothing was written; the result holds the current state.</summary>
    Conflict,

    /// <summary>The object no longer exists. Nothing was written.</summary>
    Gone,

    /// <summary>The name or the UID is taken. Nothing was written; the result holds the existing object if it was found.</summary>
    AlreadyExists,

    /// <summary>
    /// The connection was lost, and the object has changed since: most likely by this very write. The result holds the
    /// current state, and the caller compares it with what it wanted.
    /// </summary>
    Unconfirmed
}
