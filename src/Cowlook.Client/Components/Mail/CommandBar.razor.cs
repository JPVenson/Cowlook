using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>Commands for the ticked rows, or for the open one if none is ticked.</summary>
public sealed partial class CommandBar : IDisposable
{
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IFilingService Filing { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>The page decides which row comes next.</summary>
    [Parameter] public EventCallback<MessageAction> Act { get; set; }

    /// <summary>Somebody wants a quick step.</summary>
    [Parameter] public EventCallback<QuickStep> Run { get; set; }

    private bool picksTime, namesFolder;

    private IReadOnlyList<MessageRow> Targets => Selection.Count > 0
        ? [.. Selection.RowIds.Select(Mail.FindRow).OfType<MessageRow>()]
        : Reading.RowId is { } id && Mail.FindRow(id) is { } row ? [row] : [];

    /// <summary>In a folder of somebody else not everything is allowed.</summary>
    private bool Blocks(string action) => Mail.IsApplyingAction || (Mail is { IsAcrossFolders: false, Folder: { } folder } && !folder.Allows(action));

    private bool HasUnread => (Selection.IsWholeList && Mail.Folder?.Unread > 0) || Targets.Any(row => row.Thread is { } thread ? thread.UnreadCount > 0 : row.Message.IsUnread);
    private bool AllFlagged => Targets.All(row => row.Thread?.IsFlagged ?? row.Message.IsFlagged);
    private bool AllPinned => Targets.All(row => row.Thread?.IsPinned ?? row.Message.IsPinned);

    private IReadOnlyList<MenuItem> MoveItems
    {
        get
        {
            // The folders of the same mailbox. Those of another one are behind "Find a folder", because the menu would get twice as long.
            var targets = MoveTargets.Choose([.. Mail.Folders.Where(folder => folder.AccountId == MovingWithin)], Settings.MoveTargets, Mail.Folder?.Id);
            return
            [
                new("mail.move.find", $"{Text["FindFolder"]}…", () => ChooseFolderAsync("move", "MoveTo", "Move"), "search"),
                .. targets.Recent.Select((folder, index) => ToItem(folder, 0, index == 0)),
                .. targets.Others.Select((folder, index) => ToItem(folder, targets.IsComplete ? DepthOf(folder) : 0, index == 0)),
                new("mail.move.new", $"{Text["NewFolder"]}…", NameFolder, "plus", StartsGroup: true),
                .. Targets is [{ Message: { From: not null } message }] && Accounts.HasRules(message.AccountId)
                    ? [new MenuItem("mail.move.always", $"{Text["AlwaysMove"]}…", () => FilingDialogs.AlwaysMoveAsync(Filing, Shell, Text, Mail.Folders, message), "filter")] : Array.Empty<MenuItem>(),
                new("mail.copy", $"{Text["CopyTo"]}…", () => ChooseFolderAsync("copy", "CopyTo", "Copy"), "copy", IsDisabled: Selection.IsWholeList)
            ];

            MenuItem ToItem(FolderSummary folder, int depth, bool isFirst) => new("mail.move.to", Text.FolderName(folder), () => ActAsync(new("move", FolderId: folder.Id)), folder.Role ?? "folder",
                IsDisabled: !folder.CanInsert, Depth: depth, StartsGroup: isFirst);
        }
    }

    /// <summary>The mailbox of what is chosen. If it is from several, that of the folder on the screen.</summary>
    private Guid? MovingWithin => Targets.Select(row => row.Message.AccountId).Distinct().ToArray() is [var one] ? one : Mail.Folder?.AccountId;

    private IReadOnlyList<MenuItem> CategoryItems =>
    [
        .. Categories.Items.Select(category =>
        {
            var isOn = Targets.All(row => row.Message.Categories.Contains(category.Keyword));
            return new MenuItem("mail.categorize.one", Text.CategoryName(category), () => ActAsync(new("categorize", !isOn, Category: category.Keyword)), IsChecked: isOn, Colour: category.Color);
        }),
        new("mail.categorize.manage", Text["ManageCategories"], OpenCategories, "settings", StartsGroup: true)
    ];

    private IReadOnlyList<MenuItem> StepItems =>
    [
        .. Settings.QuickSteps.Select(step => new MenuItem("mail.quickStep.run", step.Name, () => Run.InvokeAsync(step), "steps", IsDisabled: QuickSteps.ToActions(step, Mail.Folders, Categories.Items) is null)),
        new("mail.quickStep.manage", Text[Settings.QuickSteps.Count == 0 ? "QuickSteps.new" : "QuickSteps.manage"], OpenSteps, "settings", StartsGroup: Settings.QuickSteps.Count > 0)
    ];

    private Task OpenSteps()
    {
        Shell.OpenSettings("quickSteps");
        return Task.CompletedTask;
    }

    private IReadOnlyList<MenuItem> SnoozeItems =>
    [
        .. LaterTimes.Create(Clock.GetLocalNow(), includesHours: true).Select(entry => new MenuItem($"mail.snooze.{entry.Label}",
            $"{Text[entry.Label]} ({entry.Time.ToString("ddd t", Text.Culture)})", () => ActAsync(new("snooze", Until: entry.Time)), "clock")),
        new("mail.snooze.custom", Text["CustomTime"], PickTime, "calendar", StartsGroup: true)
    ];

    private IReadOnlyList<MenuItem> SweepItems =>
    [
        new("mail.sweep.all", Text["SweepAll"], () => SweepAsync(keepsLatest: false, olderThan: null), "trash"),
        new("mail.sweep.keepLatest", Text["SweepKeepLatest"], () => SweepAsync(keepsLatest: true, olderThan: null), "trash"),
        new("mail.sweep.old", Text["SweepOld"], () => SweepAsync(keepsLatest: false, olderThan: Clock.GetLocalNow().AddDays(-10)), "trash")
    ];

    public void Dispose()
    {
        Mail.Changed -= Refresh;
        Reading.Changed -= Refresh;
        Selection.Changed -= Refresh;
        Categories.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Reading.Changed += Refresh;
        Selection.Changed += Refresh;
        Categories.Changed += Refresh;
    }

    private int DepthOf(FolderSummary folder)
    {
        var depth = 0;
        for (var parent = folder.ParentId; parent is not null && depth < 10; depth++)
        {
            parent = Mail.Folders.FirstOrDefault(other => other.Id == parent)?.ParentId;
        }

        return depth;
    }

    private Task OpenCategories()
    {
        Shell.OpenSettings("categories");
        return Task.CompletedTask;
    }

    private async Task ChooseFolderAsync(string action, string title, string confirm)
    {
        if (await Shell.ChooseFolderAsync(new(Text[title], Text[confirm], [], FirstAccountId: Mail.Folder?.AccountId)) is { FolderId: { } folder })
        {
            await ActAsync(new(action, FolderId: folder));
        }
    }

    private Task NameFolder()
    {
        namesFolder = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    /// <summary>If the folder cannot be made, the messages stay where they are.</summary>
    private async Task MoveToNewAsync(string name)
    {
        namesFolder = false;
        if (await Mail.CreateFolderAsync(null, name, MovingWithin) is { } id)
        {
            await ActAsync(new("move", FolderId: id));
        }
    }

    private Task PickTime()
    {
        picksTime = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task SnoozeAtAsync(DateTimeOffset time)
    {
        picksTime = false;
        return ActAsync(new("snooze", Until: time));
    }

    private async Task SweepAsync(bool keepsLatest, DateTimeOffset? olderThan)
    {
        var sender = Targets[0].Message.From!;
        if (await Shell.ConfirmAsync(Text.Format("SweepQuestion", sender.Name ?? sender.Address), Text.Format(keepsLatest ? "SweepHintKeepLatest" : olderThan is null ? "SweepHintAll" : "SweepHintOld", Mail.Folder is { } folder ? Text.FolderName(folder) : ""), Text["Sweep"]))
        {
            await Mail.SweepAsync(sender.Address, new("delete"), keepsLatest, olderThan);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private Task ActAsync(MessageAction action) => Act.InvokeAsync(action);
}
