namespace Cowlook.Contracts;

/// <summary>What somebody else may do in a mail folder. They are the rights of RFC 4314, which SOGo offers as well.</summary>
public static class FolderRightNames
{
    /// <summary>The folder is in their list.</summary>
    public const string See = "see";
    public const string Read = "read";

    /// <summary>Messages they have read are marked as read, for the owner too.</summary>
    public const string KeepSeen = "keepSeen";

    /// <summary>Flags, categories, and that a message was answered.</summary>
    public const string Flag = "flag";

    /// <summary>Put messages in, by moving or copying.</summary>
    public const string Insert = "insert";
    public const string Post = "post";
    public const string CreateFolders = "createFolders";
    public const string DeleteFolder = "deleteFolder";
    public const string Delete = "delete";

    /// <summary>Remove deleted messages for good. Moving a message away needs it.</summary>
    public const string Expunge = "expunge";

    /// <summary>Give others rights.</summary>
    public const string Administer = "administer";

    public static readonly IReadOnlyList<string> All = [See, Read, KeepSeen, Flag, Insert, Post, CreateFolders, DeleteFolder, Delete, Expunge, Administer];

    public static readonly IReadOnlyList<string> Reader = [See, Read, KeepSeen];

    public static readonly IReadOnlyList<string> Editor = [See, Read, KeepSeen, Flag, Insert, Delete, Expunge];
}
