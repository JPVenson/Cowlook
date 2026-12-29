using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Quick steps in words.</summary>
internal static class QuickStepText
{
    /// <summary>What a step does, in one line.</summary>
    public static string Describe(this MailText text, QuickStep step, IReadOnlyList<FolderSummary> folders, IReadOnlyList<Category> categories) => string.Join(" · ", step.Actions.Select(action =>
    {
        var what = text[$"QuickSteps.{QuickSteps.KindOf(action)}"];
        var where = action.FolderId is { } id ? folders.FirstOrDefault(folder => folder.Id == id) is { } folder ? text.FolderName(folder) : "?"
            : action.Category is { } keyword ? categories.FirstOrDefault(category => category.Keyword == keyword) is { } category ? text.CategoryName(category) : "?" : null;
        return where is null ? what : $"{what}: {where}";
    }));
}
