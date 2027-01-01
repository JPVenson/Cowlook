using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <remarks>
/// The order of the lines is markup, so that a screen reader hears what the eye sees. Leading element and preview
/// lines are styles of the list around the rows.
/// </remarks>
public sealed partial class MessageItem
{
    private MessageRow? shownRow;
    private object? shown;
    private bool isStale;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public MessageRow Row { get; set; } = default!;

    /// <summary>The name of the folder, where rows come from many.</summary>
    [Parameter] public string? Place { get; set; }

    /// <summary>What somebody searches for.</summary>
    [Parameter] public IReadOnlyList<string> Words { get; set; } = [];

    /// <summary>In Sent and Drafts the recipients are the interesting people.</summary>
    [Parameter] public bool ShowsRecipients { get; set; }
    [Parameter] public bool IsActive { get; set; }
    [Parameter] public bool IsSelected { get; set; }

    /// <summary>Whether the messages of the conversation are shown below.</summary>
    [Parameter] public bool IsOpen { get; set; }
    [Parameter] public EventCallback OpenChanged { get; set; }
    [Parameter] public EventCallback Opened { get; set; }

    /// <summary>True if everything up to this row is meant.</summary>
    [Parameter] public EventCallback<bool> SelectionChanged { get; set; }
    [Parameter] public EventCallback<MessageAction> Act { get; set; }
    [Parameter] public EventCallback MoveWanted { get; set; }
    [Parameter] public EventCallback<Guid> DragStarted { get; set; }
    [Parameter] public EventCallback DragEnded { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> MenuWanted { get; set; }

    /// <summary>A double click opens the message in a window of its own.</summary>
    [Parameter] public EventCallback WindowWanted { get; set; }

    private MessageSummary Message => Row.Message;

    /// <summary>Only labels the person knows. Programs leave other keywords that mean nothing to people.</summary>
    private IEnumerable<Category> Labels => Message.Categories.Select(Categories.Find).OfType<Category>();
    private bool IsUnread => Row.Thread is { } thread ? thread.UnreadCount > 0 : Message.IsUnread;
    private bool IsFlagged => Row.Thread?.IsFlagged ?? Message.IsFlagged;
    private bool IsPinned => Row.Thread?.IsPinned ?? Message.IsPinned;
    private bool HasAttachments => Row.Thread?.HasAttachments ?? Message.HasAttachments;

    /// <summary>With much room the first ones, and otherwise those the search has found.</summary>
    private IEnumerable<string> Files => (Message.Files ?? []).Where(file => Settings.Density == "roomy" || Words.Any(word => file.Contains(word, StringComparison.CurrentCultureIgnoreCase))).Take(2);
    private bool HasInvitation => Row.Thread?.HasInvitation ?? Message.HasInvitation;
    private string Subject => Reading.SubjectOf(Message) ?? Text["NoSubject"];
    private string Address => (ShowsRecipients ? Message.To is [var first, ..] ? first : null : Message.From)?.Address ?? "";

    private string Person => ShowsRecipients ? Text.People(Message.To, Message.ToCount)
        : Row.Thread is { Senders.Count: > 1 } thread ? string.Join(", ", thread.Senders)
        : Message.From?.Name ?? Message.From?.Address ?? Text["UnknownSender"];

    /// <summary>On a single line the subject needs the room that is left, so the sender comes first there.</summary>
    private (string Class, string Text)[] Lines => Settings.SenderFirst || Settings.Density == "compact"
        ? [("cl-sender", Person), ("cl-subject", Subject)]
        : [("cl-subject", Subject), ("cl-sender", Person)];

    /// <remarks>
    /// The page renders for every change in it, and drawing the rows takes most of the time. So a row is drawn only when it looks different. The
    /// callbacks are new each time and do not count: those of an earlier drawing are about the same message.
    /// </remarks>
    protected override void OnParametersSet()
    {
        var now = (Words, Place, (ShowsRecipients, IsActive, IsSelected, IsOpen), Subject, Clock.GetLocalNow().Date,
            (Settings.Actions, Settings.Highlights, Settings.Density, Settings.SenderFirst), Categories.Items, Accounts.Find(Message.AccountId), Text);
        isStale |= shownRow is null || !RowLook.IsSame(shownRow, Row) || !now.Equals(shown);
        (shownRow, shown) = (Row, now);
    }

    protected override bool ShouldRender()
    {
        var renders = isStale;
        isStale = false;
        return renders;
    }

    /// <summary>What a finger would do to this row, for the script beside this file.</summary>
    private string? SwipeOf(string choice) => RowCommand.For(choice, IsUnread, IsFlagged, IsPinned)?.Name;

    private Task Toggle() => SelectionChanged.InvokeAsync(false);

    private Task OpenOnClick(MouseEventArgs args) => args.ShiftKey ? SelectionChanged.InvokeAsync(true)
        : args.CtrlKey || args.MetaKey ? Toggle()
        : Opened.InvokeAsync();

    private Task OpenOnKeyDown(KeyboardEventArgs args) => args.Key switch
    {
        "Enter" => Opened.InvokeAsync(),
        " " => Toggle(),
        "ArrowRight" when !IsOpen && Row.Thread is { TotalCount: > 1 } => OpenChanged.InvokeAsync(),
        "ArrowLeft" when IsOpen => OpenChanged.InvokeAsync(),
        _ => Task.CompletedTask
    };
}
