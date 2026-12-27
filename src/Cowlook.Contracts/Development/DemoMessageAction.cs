using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record DemoMessageAction(
    [NotEmptyId] Guid FolderId,
    [IdList(DemoMessageAction.MaxIds)] IReadOnlyList<Guid> Ids,
    [Required, AllowedValues("read", "unread", "flag", "unflag", "pin", "unpin", "archive", "trash", "junk", "inbox")]
    string Action)
{
    public const int MaxIds = 100;
}
