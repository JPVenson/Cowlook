using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record DemoQuery(
    [NotEmptyId] Guid FolderId,
    [Required(AllowEmptyStrings = true), StringLength(512)] string Search = "",
    [Required, AllowedValues("all", "unread", "flagged")] string Filter = "all");
