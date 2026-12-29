using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>Chooses a folder by keyboard or pointer. Whatever can be dragged to a folder can also be brought there with this.</summary>
public sealed partial class FolderDialog
{
    private string query = "";
    private Guid? chosen;
    private bool isTop;
    private ElementReference input;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter, EditorRequired] public string ConfirmLabel { get; set; } = "";
    [Parameter, EditorRequired] public IReadOnlyList<FolderSummary> Folders { get; set; } = [];

    /// <summary>Whether a place outside of every folder can be chosen.</summary>
    [Parameter] public bool AllowsTopLevel { get; set; }

    /// <summary>Null for the top level.</summary>
    [Parameter] public EventCallback<Guid?> Confirmed { get; set; }
    [Parameter] public EventCallback Cancelled { get; set; }

    [Inject] private IAccountService Accounts { get; set; } = default!;

    /// <summary>With folders of several mailboxes the first one of each has its address above it.</summary>
    private IEnumerable<(FolderSummary Folder, int Depth, string? Heading)> WithHeadings
    {
        get
        {
            var hasSeveral = Folders.Select(folder => folder.AccountId).Distinct().Skip(1).Any();
            Guid? before = null;
            foreach (var (folder, depth) in Lines)
            {
                yield return (folder, depth, hasSeveral && folder.AccountId != before ? Accounts.Find(folder.AccountId)?.Address : null);
                before = folder.AccountId;
            }
        }
    }

    private IEnumerable<(FolderSummary Folder, int Depth)> Lines
    {
        get
        {
            if (query.Trim() is { Length: > 0 } wanted)
            {
                return Folders.Where(folder => folder.IsSelectable && Text.FolderName(folder).Contains(wanted, StringComparison.CurrentCultureIgnoreCase)).Select(folder => (folder, 0));
            }

            var children = Folders.ToLookup(folder => folder.ParentId);
            var known = Folders.Select(folder => folder.Id).ToHashSet();
            return Below(Folders.Where(folder => folder.ParentId is not { } parent || !known.Contains(parent)), 0);

            IEnumerable<(FolderSummary, int)> Below(IEnumerable<FolderSummary> folders, int depth) => folders.SelectMany(folder => Below(children[folder.Id], depth + 1).Prepend((folder, depth)));
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await input.FocusAsync();
        }
    }

    private void Search(ChangeEventArgs args)
    {
        // Enter takes the first hit, so it has to be the one that is marked.
        query = args.Value as string ?? "";
        (isTop, chosen) = (false, query.Trim().Length == 0 ? null : Lines.Select(line => (Guid?)line.Folder.Id).FirstOrDefault());
    }

    private Task ConfirmAsync() => chosen is null && !isTop ? Task.CompletedTask : Confirmed.InvokeAsync(chosen);

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Escape" => Cancelled.InvokeAsync(),
        "Enter" => ConfirmAsync(),
        _ => Task.CompletedTask
    };
}
