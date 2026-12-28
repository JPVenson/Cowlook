namespace Cowlook.Server.Services.Sync;

/// <summary>What an account does first. Somebody who waits goes before everything that nobody sees.</summary>
public enum JobPriority
{
    /// <summary>Opening a message, or the first look into a folder.</summary>
    Interactive,

    /// <summary>A change somebody has asked for.</summary>
    Command,

    /// <summary>Sending, which has to go on while folders are read.</summary>
    Delivery,

    /// <summary>Folders the server says have changed.</summary>
    Live,

    /// <summary>Older messages or previews of what is on the screen.</summary>
    Fill
}
