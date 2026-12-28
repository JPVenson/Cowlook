using Cowlook.Contracts;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Shell;

/// <summary>What a page can ask of the frame around it. Pages get it as a cascading parameter.</summary>
public sealed class ShellContext(Action<string?, RuleEntry?> openSettings, Func<string, string?, string, Task<bool>> confirm,
    Func<FolderQuestion, Task<FolderAnswer?>> chooseFolder, Func<bool, Task> signOut, Action refresh)
{
    /// <summary>Gets every key that no text field has used. The page sets it while it is shown.</summary>
    public Func<KeyboardEventArgs, Task>? Shortcut { get; set; }

    /// <summary>What to say to screen readers, for example that a change could not be saved. Null for nothing.</summary>
    public string? Status { get; private set; }

    /// <summary>Whether a dialog of the page covers everything, so that the rest must not be reachable.</summary>
    public bool IsCovered { get; private set; }

    /// <param name="page">Name of a page of the settings, or null for the first.</param>
    /// <param name="newRule">A rule to begin with, on the page <c>rules</c>.</param>
    public void OpenSettings(string? page = null, RuleEntry? newRule = null) => openSettings(page, newRule);

    /// <summary>Asks before something that cannot be taken back.</summary>
    /// <param name="title">The question.</param>
    /// <param name="confirmLabel">What the button does, in the words of the question.</param>
    /// <returns>Whether the person wants it.</returns>
    public Task<bool> ConfirmAsync(string title, string? message, string confirmLabel) => confirm(title, message, confirmLabel);

    /// <returns>The folder the person has chosen, or null if they changed their mind.</returns>
    public Task<FolderAnswer?> ChooseFolderAsync(FolderQuestion asked) => chooseFolder(asked);

    /// <summary>Ends the session, or all of them. Asks first if a message has not left yet.</summary>
    public Task SignOutAsync(bool everywhere = false) => signOut(everywhere);

    public void Report(string? status)
    {
        if (Status != status)
        {
            Status = status;
            refresh();
        }
    }

    public void Cover(bool isCovered)
    {
        if (IsCovered != isCovered)
        {
            IsCovered = isCovered;
            refresh();
        }
    }
}
