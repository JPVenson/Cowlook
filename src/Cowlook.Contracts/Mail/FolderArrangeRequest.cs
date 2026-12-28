using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>
/// Gives folders their order by hand. It counts among the folders of the same parent; those without a place follow by name. Folders that
/// are gone meanwhile are passed over, as are folders with a role and those of somebody else, which cannot be arranged.
/// </summary>
/// <param name="FolderIds">All folders of one parent, in the order they shall have.</param>
/// <param name="IsByName">Forgets the places of these folders, so that they are ordered by name again.</param>
public sealed record FolderArrangeRequest([Required, ItemCount(FolderArrangeRequest.Most, 1)] IReadOnlyList<Guid> FolderIds, bool IsByName = false)
{
    public const int Most = 1000;
}
