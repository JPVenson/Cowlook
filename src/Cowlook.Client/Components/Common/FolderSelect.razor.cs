using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>All folders of the mailbox as a tree in a list box. What is in the trash is no place to put something.</summary>
public sealed partial class FolderSelect
{
    private readonly string errorId = $"cl-folder-{Guid.NewGuid():N}";
    private ElementReference select;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<FolderSummary> Folders { get; set; } = [];

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    [Parameter] public Guid? Selected { get; set; }

    /// <summary>What a folder that does not exist any more was called.</summary>
    [Parameter] public string? MissingName { get; set; }

    [Parameter] public string? Error { get; set; }

    [Parameter] public bool Disabled { get; set; }

    /// <summary>Folders that are shown, because what is in them may be chosen, and cannot be chosen themselves.</summary>
    [Parameter] public Func<FolderSummary, bool> CanChoose { get; set; } = _ => true;

    [Parameter] public EventCallback<Guid?> Changed { get; set; }

    private string? Known => Selected is { } id && Lines.Any(line => line.Folder.Id == id) ? $"{id}" : null;

    private IEnumerable<(FolderSummary Folder, int Depth)> Lines
    {
        get
        {
            var children = Folders.ToLookup(folder => folder.ParentId);
            var known = Folders.Select(folder => folder.Id).ToHashSet();
            return Below(Folders.Where(folder => folder.ParentId is not { } parent || !known.Contains(parent)), 0);

            IEnumerable<(FolderSummary, int)> Below(IEnumerable<FolderSummary> folders, int depth) => folders.SelectMany(folder =>
                (folder.Role == "trash" ? [] : Below(children[folder.Id], depth + 1)).Prepend((folder, depth)));
        }
    }

    public ValueTask FocusAsync() => select.FocusAsync();

    private Task ChooseAsync(ChangeEventArgs args) => Changed.InvokeAsync(Guid.TryParse(args.Value as string, out var id) ? id : null);
}
