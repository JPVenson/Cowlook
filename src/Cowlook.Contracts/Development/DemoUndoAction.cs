using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record DemoUndoAction(
    [NotEmptyId] Guid FolderId,
    [Required, StringLength(128)] string UndoToken);
