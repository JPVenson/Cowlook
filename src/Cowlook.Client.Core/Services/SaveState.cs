namespace Cowlook.Client.Core.Services;

public enum SaveState
{
    /// <summary>Nothing has been written yet.</summary>
    Untouched,
    Changed,
    Saving,
    Saved,

    /// <summary>The server could not be reached. The next attempt comes by itself.</summary>
    Failed,

    /// <summary>Somebody has changed the draft in another window. A person has to decide.</summary>
    Conflict,

    /// <summary>The draft was deleted or sent elsewhere.</summary>
    Gone
}
