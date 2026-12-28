using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Who else may use an address book. Every change is made at once (specs/ui-06, section 3.4).</summary>
public sealed partial class BookShareDialog
{
    private string preset = SharePresets.Read;

    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Parameter, EditorRequired] public AddressBookSummary Book { get; set; } = default!;

    private string Title => Text.Format("Share.title", Book.Name);

    /// <summary>Opens the dialog in which the colleague adds it.</summary>
    private string Link => $"{Navigation.BaseUri}people?share={Uri.EscapeDataString(Session.MailboxAddress)}";

    protected override string PersonOf(AddressBookShare share) => share.Person;

    protected override Task<SharingAnswer<IReadOnlyList<AddressBookShare>>> ReadAsync() => ItemsOf(Sharing.ListBookSharesAsync(Book.Id), list => list.Items);

    private static IEnumerable<(string Right, bool IsOn, Func<AddressBookShareRequest, bool, AddressBookShareRequest> Change)> RightsOf(AddressBookShare share) =>
    [
        ("read", share.CanRead, (now, isOn) => now with { CanRead = isOn }), ("edit", share.CanEdit, (now, isOn) => now with { CanEdit = isOn }),
        ("create", share.CanCreate, (now, isOn) => now with { CanCreate = isOn }), ("delete", share.CanDelete, (now, isOn) => now with { CanDelete = isOn })
    ];

    private string NameOf(AddressBookShare share) => share.Kind == "everybody" ? Text["Share.everybody"] : share.Kind == "group" ? Text.Format("Share.group", share.Name ?? share.Person) : share.Name ?? share.Person;

    private Task AddAsync()
    {
        var choice = preset;
        return AddAsync(person => ShareAsync(SharePresets.ForBook(person, choice)));
    }

    private Task ChooseAsync(AddressBookShare share, string? choice)
    {
        if (choice is null or SharePresets.Custom)
        {
            Opened = share.Person;
            return Task.CompletedTask;
        }

        return ChangeAsync(share, _ => SharePresets.ForBook(share.Person, choice));
    }

    private Task RemoveAsync(AddressBookShare share) => RemoveAsync(share, person => ItemsOf(Sharing.UnshareBookAsync(Book.Id, person), list => list.Items));

    private Task ChangeAsync(AddressBookShare share, Func<AddressBookShareRequest, AddressBookShareRequest> change) => ChangeAsync(share, known => ShareAsync(change(known.ToRequest())));

    private Task<SharingAnswer<IReadOnlyList<AddressBookShare>>> ShareAsync(AddressBookShareRequest request) => ItemsOf(Sharing.ShareBookAsync(Book.Id, request), list => list.Items);
}
