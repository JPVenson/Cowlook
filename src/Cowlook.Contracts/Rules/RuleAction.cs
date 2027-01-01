using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Type">A constant of <see cref="RuleActionTypes"/>.</param>
/// <param name="FolderId">For <c>moveToFolder</c> and <c>copyToFolder</c>.</param>
/// <param name="Recipients">For <c>redirectTo</c>.</param>
/// <param name="FolderPath">Only in answers: name of the folder at the mail server, which also tells what a missing one was.</param>
/// <param name="Category">For <c>categorize</c>: <see cref="Contracts.Category.Keyword"/> of the label. It does not have to be in the list of the person.</param>
public sealed record RuleAction(
    [AllowedValues(RuleActionTypes.MoveToFolder, RuleActionTypes.CopyToFolder, RuleActionTypes.Delete, RuleActionTypes.MarkAsRead,
        RuleActionTypes.Flag, RuleActionTypes.Categorize, RuleActionTypes.MarkAsJunk, RuleActionTypes.RedirectTo)] string Type,
    Guid? FolderId = null,
    IReadOnlyList<string>? Recipients = null,
    string? FolderPath = null,
    string? Category = null);
