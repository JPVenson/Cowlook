using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Sync;

/// <summary>Decides which folder has which role, and in which order folders are shown (architecture/04, section 8.3).</summary>
internal static class FolderRoleResolver
{
    public static IReadOnlyList<ListedFolderDto> Resolve(IReadOnlyList<RemoteFolder> folders)
    {
        var roles = new Dictionary<string, string>(StringComparer.Ordinal);
        var inbox = folders.FirstOrDefault(folder => folder.SpecialUse == FolderRoles.Inbox)?.Path;
        foreach (var role in FolderRoles.All)
        {
            // What the server says counts more than a name, and a name at the top more than one below the inbox, where some servers keep every folder.
            var chosen = folders.Where(folder => folder.IsSelectable && !folder.IsShared && !roles.ContainsKey(folder.Path))
                .Select(folder => (Folder: folder, Rank: folder.SpecialUse is null && (folder.ParentPath is null || folder.ParentPath == inbox) ? UsualFolderNames.RankOf(role, folder.Name) : null))
                .Where(entry => entry.Folder.SpecialUse == role || entry.Rank is not null)
                .OrderBy(entry => entry.Folder.SpecialUse != role).ThenBy(entry => entry.Folder.ParentPath is not null).ThenBy(entry => entry.Rank ?? UsualFolderNames.RankOf(role, entry.Folder.Name) ?? int.MaxValue)
                .ThenBy(entry => entry.Folder.Path, StringComparer.Ordinal).Select(entry => entry.Folder).FirstOrDefault();
            if (chosen is not null)
            {
                roles[chosen.Path] = role;
            }
        }

        var order = FolderRoles.All.Index().ToDictionary(entry => entry.Item, entry => entry.Index, StringComparer.Ordinal);
        return [.. folders.OrderBy(folder => folder.IsShared)
            .ThenBy(folder => roles.TryGetValue(folder.Path, out var role) ? order[role] : order.Count)
            .ThenBy(folder => folder.Path, StringComparer.CurrentCultureIgnoreCase)
            .Select((folder, index) => new ListedFolderDto(folder.Path, folder.Name, folder.ParentPath, roles.GetValueOrDefault(folder.Path),
                folder.IsSelectable, folder.IsShared, folder.Total, folder.Unread, index, folder.Rights))];
    }
}
