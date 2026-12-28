using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Who else may use a mail folder, or the whole mailbox. Every change is made at once, as SOGo does it (specs/ui-02, section 7.8).</summary>
public sealed partial class FolderShareDialog
{
    private string scope = "folder", preset = SharePresets.Reader;

    [Parameter, EditorRequired] public FolderSummary Folder { get; set; } = default!;

    /// <summary>Whether there are folders below it.</summary>
    [Parameter] public bool HasChildren { get; set; }

    private string Title => Text.Format("Share.title", Text.FolderName(Folder));

    private IReadOnlyList<string> Scopes => HasChildren ? ["folder", "below", "mailbox"] : ["folder", "mailbox"];

    protected override string PersonOf(FolderShare share) => share.Person;

    protected override Task<SharingAnswer<IReadOnlyList<FolderShare>>> ReadAsync() => ItemsOf(Sharing.ListAsync(Folder), list => list.Items);

    private string NameOf(FolderShare share) => share.Kind == "everybody" ? Text["Share.everybody"] : share.Kind == "group" ? Text.Format("Share.group", share.Person[(share.Person.IndexOf('=', StringComparison.Ordinal) + 1)..]) : share.Person;

    private Task AddAsync()
    {
        var (place, rights) = (scope, SharePresets.ForFolder(preset));
        return AddAsync(person => ItemsOf(Sharing.ShareAsync(Folder, person, rights, place), list => list.Items));
    }

    private Task ChooseAsync(FolderShare share, string? choice)
    {
        if (choice is null or SharePresets.Custom)
        {
            Opened = share.Person;
            return Task.CompletedTask;
        }

        return ChangeAsync(share, _ => SharePresets.ForFolder(choice));
    }

    private Task ToggleAsync(FolderShare share, string right, bool isOn) =>
        ChangeAsync(share, now => [.. FolderRightNames.All.Where(name => name == right ? isOn : now.Contains(name))]);

    private Task RemoveAsync(FolderShare share)
    {
        var place = scope;
        return RemoveAsync(share, person => ItemsOf(Sharing.UnshareAsync(Folder, person, place), list => list.Items));
    }

    /// <summary>Whoever is left without any right is taken off the list.</summary>
    private Task ChangeAsync(FolderShare share, Func<IReadOnlyList<string>, IReadOnlyList<string>> change)
    {
        var place = scope;
        return ChangeAsync(share, known => ItemsOf(change(known.Rights) is { Count: > 0 } rights
            ? Sharing.ShareAsync(Folder, known.Person, rights, place) : Sharing.UnshareAsync(Folder, known.Person, place), list => list.Items));
    }
}
