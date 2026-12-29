using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Asks before mail that is still to come goes elsewhere. The list, the open message and the command bar offer the same.</summary>
internal static class FilingDialogs
{
    public static async Task IgnoreAsync(IFilingService filing, ShellContext shell, MailText text, MessageSummary message)
    {
        if (await shell.ConfirmAsync(text["Ignore.question"], text["Ignore.hint"], text["Ignore.confirm"]) && !await filing.IgnoreAsync(message, text["Ignore.rule"]))
        {
            // The page of the rules says what is in the way, for example a filter of another program.
            shell.OpenSettings("rules");
        }
    }

    public static async Task AlwaysMoveAsync(IFilingService filing, ShellContext shell, MailText text, IReadOnlyList<FolderSummary> folders, MessageSummary message)
    {
        var question = new FolderQuestion(text.Format("AlwaysMove.question", message.From!.Name ?? message.From.Address), text["AlwaysMove.confirm"], [], AccountId: message.AccountId);
        if (await shell.ChooseFolderAsync(question) is { FolderId: { } id } && folders.FirstOrDefault(folder => folder.Id == id) is { } target
            && !await filing.AlwaysMoveAsync(message, id, text.Format("AlwaysMove.rule", text.FolderName(target))))
        {
            shell.OpenSettings("rules");
        }
    }
}
