namespace Cowlook.Contracts;

/// <summary>What somebody else may do with one kind of entries in a calendar, each level including the ones before.</summary>
public static class ShareLevels
{
    public const string None = "none";

    /// <summary>When something is, and nothing else.</summary>
    public const string Busy = "busy";
    public const string Read = "read";

    /// <summary>Answer invitations in the name of the owner.</summary>
    public const string Respond = "respond";
    public const string Write = "write";

    public static readonly IReadOnlyList<string> All = [None, Busy, Read, Respond, Write];

    /// <summary>Stands for everybody who has a mailbox at the same mail server and no entry of their own.</summary>
    public const string Everybody = "everybody";
}
