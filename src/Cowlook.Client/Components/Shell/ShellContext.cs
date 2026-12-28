using Cowlook.Contracts;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Shell;

/// <summary>What a page can ask of the frame around it. Pages get it as a cascading parameter.</summary>
public sealed class ShellContext(Action<string?, RuleEntry?> openSettings, Func<string, string?, string, Task<bool>> confirm,
    Func<FolderQuestion, Task<FolderAnswer?>> chooseFolder, Func<bool, Task> signOut, Action refresh)
{
    private readonly HashSet<object> covering = [];
    private object? page;

    /// <summary>Gets every key that no text field has used.</summary>
    public Func<KeyboardEventArgs, Task>? Shortcut { get; private set; }

    /// <summary>Asks for news of what the page shows, if that is more than mail.</summary>
    public Func<Task>? Synchronise { get; private set; }

    /// <summary>Opens a message the frame tells about. Null while another page than mail is shown.</summary>
    public Func<MessageSummary, Task>? OpenMessage { get; private set; }

    /// <summary>The message the mail page opens as soon as it is there.</summary>
    public MessageSummary? WantedMessage { get; set; }

    /// <summary>What to say to screen readers, for example that a change could not be saved. Null for nothing.</summary>
    public string? Status { get; private set; }

    /// <summary>Whether a dialog of the page covers everything, so that the rest must not be reachable.</summary>
    public bool IsCovered => covering.Count > 0;

    /// <summary>A page is shown and does what the frame cannot do by itself.</summary>
    public void Enter(object shownPage, Func<KeyboardEventArgs, Task> shortcut, Func<Task>? synchronise = null, Func<MessageSummary, Task>? openMessage = null) =>
        (page, Shortcut, Synchronise, OpenMessage) = (shownPage, shortcut, synchronise, openMessage);

    /// <summary>A page has gone. The next one has entered before that, and keeps what it has said.</summary>
    public void Leave(object gonePage)
    {
        if (page == gonePage)
        {
            (page, Shortcut, Synchronise, OpenMessage) = (null, null, null, null);
        }
    }

    /// <param name="name">Of a page of the settings, or null for the first.</param>
    /// <param name="newRule">A rule to begin with, on the page <c>rules</c>.</param>
    public void OpenSettings(string? name = null, RuleEntry? newRule = null) => openSettings(name, newRule);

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

    /// <param name="owner">Whose dialog it is. The frame stays covered until everybody has closed theirs.</param>
    public void Cover(object owner, bool isCovered)
    {
        var was = IsCovered;
        _ = isCovered ? covering.Add(owner) : covering.Remove(owner);
        if (IsCovered != was)
        {
            refresh();
        }
    }
}
