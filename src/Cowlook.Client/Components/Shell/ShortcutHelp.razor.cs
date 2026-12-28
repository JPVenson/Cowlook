using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Shell;

/// <summary>Every key that does something. A new shortcut gets a line here.</summary>
public sealed partial class ShortcutHelp
{
    private static readonly (string Title, (string Keys, string Label)[] Keys)[] Groups =
    [
        ("Mail",
        [
            ("n", "NewMail"), ("r", "Reply"), ("a", "ReplyAll"), ("f", "Forward"), ("e", "Archive"), ("Del", "Delete"), ("q", "MarkRead"), ("u", "MarkUnread"), ("Ins", "Flag"),
            ("↑ ↓", "NextMessage"), ("Space", "SelectRow"), ("Esc", "ClearSelection"), ("/", "Search")
        ]),
        ("KeysWriting",
        [
            ("Ctrl Enter", "Send"), ("Ctrl S", "SaveDraft"), ("Esc", "CloseKeepsDraft"), ("Ctrl B", "Bold"), ("Ctrl I", "Italic"), ("Ctrl U", "Underline"), ("Ctrl K", "InsertLink"),
            ("Ctrl Shift V", "PasteText"), ("Alt F10", "Formatting")
        ]),
        ("Calendar",
        [
            ("n", "Calendar.NewEvent"), ("Enter", "Calendar.Open"), ("Space", "Calendar.PeekKey"), ("m", "Calendar.MoveWithKeys"), ("Del", "Delete"), ("Shift ← →", "Calendar.StepKey"),
            ("Shift Alt Y", "Calendar.Today"), ("Shift Alt 1\u20115", "Calendar.View")
        ]),
        ("Tasks", [("n", "Todo.AddTask"), ("↑ ↓", "Todo.NextTask"), ("Alt ↑ ↓", "Todo.Rearrange"), ("Del", "Todo.Delete"), ("Esc", "Todo.CloseDetails"), ("/", "Todo.Search")]),
        ("People", [("n", "Person.New"), ("Del", "Person.Delete"), ("Esc", "Person.Back"), ("/", "Person.Search")]),
        ("KeysEverywhere", [("?", "KeyboardShortcuts")])
    ];

    private ElementReference closeButton;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await closeButton.FocusAsync();
        }
    }
}
