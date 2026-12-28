using Cowlook.Client.Components.Common;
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
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>The page decides which row comes next.</summary>
    [Parameter] public EventCallback<MessageAction> Act { get; set; }

    private IReadOnlyList<MessageRow> Targets => Selection.RowIds.Count > 0
        ? [.. Selection.RowIds.Select(Mail.FindRow).OfType<MessageRow>()]
        : Reading.RowId is { } id && Mail.FindRow(id) is { } row ? [row] : [];

    private bool HasUnread => Targets.Any(row => row.Thread is { } thread ? thread.UnreadCount > 0 : row.Message.IsUnread);
    private bool AllFlagged => Targets.All(row => row.Thread?.IsFlagged ?? row.Message.IsFlagged);
    private bool AllPinned => Targets.All(row => row.Thread?.IsPinned ?? row.Message.IsPinned);

    private IReadOnlyList<MenuItem> MoveItems => [.. Mail.Folders.Where(folder => folder.IsSelectable && folder.Id != Mail.Folder?.Id)
        .Select(folder => new MenuItem("mail.move.to", Text.FolderName(folder), () => ActAsync(new("move", FolderId: folder.Id)), folder.Role ?? "folder", Depth: DepthOf(folder)))];

    public void Dispose()
    {
        Mail.Changed -= Refresh;
        Reading.Changed -= Refresh;
        Selection.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Reading.Changed += Refresh;
        Selection.Changed += Refresh;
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

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private Task ActAsync(MessageAction action) => Act.InvokeAsync(action);
}
