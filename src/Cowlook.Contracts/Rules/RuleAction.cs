using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Type">A constant of <see cref="RuleActionTypes"/>.</param>
/// <param name="FolderId">For <c>moveToFolder</c> and <c>copyToFolder</c>.</param>
/// <param name="Recipients">For <c>redirectTo</c>.</param>
/// <param name="FolderPath">Only in answers: name of the folder at the mail server, which also tells what a missing one was.</param>
public sealed record RuleAction(
    [AllowedValues(RuleActionTypes.MoveToFolder, RuleActionTypes.CopyToFolder, RuleActionTypes.Delete, RuleActionTypes.MarkAsRead,
        RuleActionTypes.Flag, RuleActionTypes.MarkAsJunk, RuleActionTypes.RedirectTo)] string Type,
    Guid? FolderId = null,
    IReadOnlyList<string>? Recipients = null,
    string? FolderPath = null);
