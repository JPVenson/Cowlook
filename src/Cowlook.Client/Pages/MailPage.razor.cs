using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Pages;

public sealed partial class MailPage
{
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;

    private static readonly (string Filter, string Key)[] Filters = [("all", "All"), ("unread", "Unread"), ("flagged", "Flagged")];
    private MailText Text { get; set; } = new("auto", fallback: "en");

    private string search = string.Empty;
    private string filter = "all";
    private string? panel;
    private bool foldersVisible = true;
    private bool reading;
    private string? readingPosition;
    private bool focusSubject;
    private bool oldestFirst;
    private Guid? selectedId;
    private readonly HashSet<Guid> selectedIds = [];
    private DemoMessage? original;
    private ElementReference listTitle, subjectTitle, searchBox, drawerButton, drawerClose;
    private ElementReference settingsButton, composeButton, replyButton, forwardButton;
    private ElementReference? focusAfterRender;

    private IEnumerable<DemoMessage> Ordered => oldestFirst
        ? Mail.Messages.OrderByDescending(m => m.IsPinned).ThenBy(m => m.ReceivedAt)
        : Mail.Messages.OrderByDescending(m => m.IsPinned).ThenByDescending(m => m.ReceivedAt);
    private IEnumerable<IReadOnlyList<DemoMessage>> Conversations => Ordered
        .GroupBy(ConversationKey)
        .Select(group => (IReadOnlyList<DemoMessage>)group.ToArray());
    private readonly HashSet<string> expandedConversations = [];

    private bool HasWriteError => Mail.HasWriteError || Settings.HasWriteError || Session.HasSignOutError;

    /// <summary>Whether the current message is on screen. Without a reading pane it is only while somebody reads it.</summary>
    private bool IsShown => reading || !IsFullView;

    private bool IsFullView => Settings.ReadingPosition == "hidden";

    private DemoMessage? Current =>
        Mail.Messages.FirstOrDefault(m => m.Id == selectedId) ?? Ordered.FirstOrDefault();

    private string DateGroupLabel(DateTime date, DateTime today) => date switch
    {
        var value when value == today => Text["Today"],
        var value when value == today.AddDays(-1) => Text["Yesterday"],
        _ => date.ToString("D", Text.Culture)
    };

    private static string ConversationKey(DemoMessage message) =>
        message.ConversationId ?? message.Id.ToString("N");

    private string ConversationSenders(IReadOnlyList<DemoMessage> messages) =>
        string.Join("; ", messages.Select(message => message.Sender).Distinct(StringComparer.Ordinal));

    private void ToggleConversation(string key)
    {
        if (!expandedConversations.Add(key))
            expandedConversations.Remove(key);
    }

    private void ToggleConversationSelected(IReadOnlyList<DemoMessage> messages, ChangeEventArgs args)
    {
        if (args.Value is bool checkedValue && checkedValue)
            selectedIds.UnionWith(messages.Select(message => message.Id));
        else
            foreach (var message in messages)
                selectedIds.Remove(message.Id);
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        await Session.LoadAsync();
        FollowSettings();
    }

    private void FollowSettings()
    {
        Text = new(Settings.Language, Session.Ui.Cultures?[0] ?? "en");
        if (readingPosition != Settings.ReadingPosition)
        {
            // A message opened in the old place would otherwise cover the list in the new one.
            readingPosition = Settings.ReadingPosition;
            reading = false;
        }
    }

    private void Open(Guid id)
    {
        if (!Mail.Messages.Any(message => message.Id == id))
            return;

        selectedId = id;
        reading = true;
        focusSubject = true;
    }

    private void OpenOnKeyDown(KeyboardEventArgs args, Guid id)
    {
        if (args.Key is "Enter" or " ")
            Open(id);
    }

    private void ToggleSelected(Guid id)
    {
        if (!selectedIds.Remove(id))
            selectedIds.Add(id);
    }

    private async Task ToggleSelectAllAsync(ChangeEventArgs args)
    {
        if (args.Value is bool checkedValue && checkedValue)
            selectedIds.UnionWith(Mail.Messages.Select(message => message.Id));
        else
            selectedIds.Clear();
        await InvokeAsync(StateHasChanged);
    }

    private void ClearSelection() => selectedIds.Clear();

    private async Task ApplySelectedAsync(string action)
    {
        var ids = selectedIds.ToArray();
        await Mail.ApplyActionAsync(ids, action);
        selectedIds.Clear();
    }

    private Task BulkReadAsync() => ApplySelectedAsync("read");
    private Task BulkUnreadAsync() => ApplySelectedAsync("unread");
    private Task BulkFlagAsync() => ApplySelectedAsync("flag");
    private Task BulkPinAsync() => ApplySelectedAsync("pin");
    private Task BulkArchiveAsync() => ApplySelectedAsync("archive");
    private Task BulkJunkAsync() => ApplySelectedAsync("junk");
    private Task BulkTrashAsync() => ApplySelectedAsync("trash");
    private Task UndoAsync() => Mail.UndoLastActionAsync();

    private void Back()
    {
        reading = false;
        focusAfterRender = listTitle;
    }

    private void NewMail() => panel = "New";
    private void Reply(DemoMessage selected) => (panel, original) = ("Reply", selected);
    private void Forward(DemoMessage selected) => (panel, original) = ("Forward", selected);
    private Task ApplyActionAsync(DemoMessage selected, string action) =>
        Mail.ApplyActionAsync([selected.Id], action);
    private Task ToggleReadAsync(DemoMessage selected) =>
        ApplyActionAsync(selected, selected.IsUnread ? "read" : "unread");
    private Task ToggleFlagAsync(DemoMessage selected) =>
        ApplyActionAsync(selected, selected.IsFlagged ? "unflag" : "flag");
    private Task TogglePinAsync(DemoMessage selected) =>
        ApplyActionAsync(selected, selected.IsPinned ? "unpin" : "pin");
    private Task ArchiveAsync(DemoMessage selected) => ApplyActionAsync(selected, "archive");
    private Task TrashAsync(DemoMessage selected) => ApplyActionAsync(selected, "trash");
    private void OpenSettings() => panel = "Settings";
    private void OpenFolders() => panel = "Folders";

    private void Close()
    {
        focusAfterRender = panel switch
        {
            "Folders" => drawerButton,
            "Settings" => settingsButton,
            "Reply" when Current is not null => replyButton,
            "Forward" when Current is not null => forwardButton,
            _ => composeButton
        };
        panel = null;
        original = null;
    }

    private void CloseOnEscape(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
            Close();
    }

    private async Task SelectFolderAsync(Guid id)
    {
        panel = null;
        reading = false;
        search = string.Empty;
        filter = "all";
        selectedId = null;
        selectedIds.Clear();
        focusAfterRender = listTitle;
        await Mail.SelectFolderAsync(id);
    }

    private Task FilterAsync(string value)
    {
        filter = value;
        return SearchAsync(search);
    }

    private Task ResetAsync()
    {
        filter = "all";
        return SearchAsync(string.Empty);
    }

    private Task SearchAsync(string value)
    {
        reading = false;
        selectedId = null;
        selectedIds.Clear();
        search = value;
        return Mail.SearchAsync(value, filter);
    }

    private async Task ShortcutAsync(KeyboardEventArgs args)
    {
        if (args.Key == "/" && !args.CtrlKey && !args.MetaKey && !args.AltKey)
            await searchBox.FocusAsync();
        else if (args.Key == "Escape" && reading && IsFullView)
            Back();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (panel == "Folders")
            await drawerClose.FocusAsync();
        else if (focusSubject && Current is not null)
        {
            focusSubject = false;
            await subjectTitle.FocusAsync();
        }
        else if (focusAfterRender is { } target)
        {
            focusAfterRender = null;
            await target.FocusAsync();
        }
    }
}
