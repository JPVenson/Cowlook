using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Sync;

/// <summary>Decides which folder has which role, and in which order folders are shown (architecture/04, section 8.3).</summary>
internal static class FolderRoleResolver
{
    private static readonly Dictionary<string, string[]> UsualNames = new(StringComparer.Ordinal)
    {
        [FolderRoles.Snoozed] = ["Snoozed"],
        [FolderRoles.Drafts] = ["Drafts", "Entwürfe"],
        [FolderRoles.Sent] = ["Sent", "Sent Items", "Sent Messages", "Gesendet", "Gesendete Objekte"],
        [FolderRoles.Archive] = ["Archive", "Archives", "Archiv"],
        [FolderRoles.Junk] = ["Junk", "Spam", "Junk E-Mail"],
        [FolderRoles.Trash] = ["Trash", "Deleted Items", "Deleted Messages", "Papierkorb", "Gelöschte Objekte"]
    };

    public static IReadOnlyList<ListedFolderDto> Resolve(IReadOnlyList<RemoteFolder> folders)
    {
        var roles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var role in FolderRoles.All)
        {
            var names = UsualNames.GetValueOrDefault(role) ?? [];
            var chosen = folders.Where(folder => folder.IsSelectable && !folder.IsShared && !roles.ContainsKey(folder.Path))
                .Where(folder => folder.SpecialUse == role || (folder.SpecialUse is null && folder.ParentPath is null && names.Contains(folder.Name, StringComparer.OrdinalIgnoreCase)))
                .OrderBy(folder => folder.SpecialUse != role).ThenBy(folder => folder.ParentPath is not null)
                .ThenBy(folder => names is [var first, ..] && folder.Name != first).ThenBy(folder => folder.Path, StringComparer.Ordinal).FirstOrDefault();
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
