using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What somebody may do in a folder a colleague shares with them. In their own folders everything is allowed.</summary>
public static class FolderPermissions
{
    public static bool Allows(this FolderSummary folder, MessageAction action) => folder.Allows(action.Type);

    /// <param name="action">The type of a <see cref="MessageAction"/>.</param>
    public static bool Allows(this FolderSummary folder, string action) => action switch
    {
        "setRead" => folder.CanMarkRead,
        "setFlagged" or "setPinned" or "categorize" => folder.CanFlag,
        "copy" => true,

        // Everything else takes the message away from here.
        _ => folder.CanDelete
    };
}
