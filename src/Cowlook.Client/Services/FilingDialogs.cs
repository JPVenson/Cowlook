using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Asks before mail that is still to come goes elsewhere. The list, the open message and the command bar offer the same.</summary>
internal static class FilingDialogs
{
    /// <returns>Whether the conversation has gone.</returns>
    public static async Task<bool> IgnoreAsync(IFilingService filing, ShellContext shell, MailText text, MessageSummary message) =>
        await shell.ConfirmAsync(text["Ignore.question"], text["Ignore.hint"], text["Ignore.confirm"]) && Explain(shell, await filing.IgnoreAsync(message, text["Ignore.rule"]));

    /// <returns>Whether the message has gone.</returns>
    public static async Task<bool> AlwaysMoveAsync(IFilingService filing, ShellContext shell, MailText text, IReadOnlyList<FolderSummary> folders, MessageSummary message)
    {
        // Where a rule can put nothing. One with others below it stays, because it would take them along.
        Guid[] closed = [.. folders.Where(folder => folder is { IsSelectable: true, CanDeliver: false } && folders.All(other => other.ParentId != folder.Id)).Select(folder => folder.Id)];
        var question = new FolderQuestion(text.Format("AlwaysMove.question", message.From!.Name ?? message.From.Address), text["AlwaysMove.confirm"], closed, AccountId: message.AccountId);
        return await shell.ChooseFolderAsync(question) is { FolderId: { } id } && folders.FirstOrDefault(folder => folder.Id == id) is { } target
            && Explain(shell, await filing.AlwaysMoveAsync(message, id, text.Format("AlwaysMove.rule", text.FolderName(target, folders)))) && id != message.FolderId;
    }

    /// <summary>If it did not work, the page of the rules says what is in the way, for example a filter of another program.</summary>
    private static bool Explain(ShellContext shell, bool isDone)
    {
        if (!isDone)
        {
            shell.OpenSettings("rules");
        }

        return isDone;
    }
}
