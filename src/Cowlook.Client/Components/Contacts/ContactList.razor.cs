using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Contacts;

/// <summary>The people of an address book in the order of their family names.</summary>
public sealed partial class ContactList : IAsyncDisposable
{
    /// <summary>The same number is in contacts.css. A jump to a letter relies on all rows being equal.</summary>
    private const int RowHeight = 58;

    private Virtualize<Entry>? rows;
    private ElementReference host, title;
    private ScriptModule? script;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IJSRuntime Browser { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Before the title, for a button that opens the address books on a small screen.</summary>
    [Parameter] public RenderFragment? LeadingContent { get; set; }
    [Parameter] public EventCallback<ContactSummary> Opened { get; set; }
    [Parameter] public EventCallback Created { get; set; }
    [Parameter] public EventCallback ListCreated { get; set; }
    [Parameter] public EventCallback DuplicatesWanted { get; set; }

    private IReadOnlyList<MenuItem> OrderItems =>
    [
        new("people.order.lastName", Text["Person.Order.lastName"], () => OrderAsync(byFirstName: false), IsChecked: !Settings.SortsByFirstName),
        new("people.order.firstName", Text["Person.Order.firstName"], () => OrderAsync(byFirstName: true), IsChecked: Settings.SortsByFirstName)
    ];

    private async Task OrderAsync(bool byFirstName)
    {
        await Settings.SetGeneralAsync(new(PeopleOrder: byFirstName ? "firstName" : "lastName"));
        await Contacts.OrderAsync(byFirstName);
    }

    private IReadOnlyList<MenuItem> NewItems =>
    [
        new("people.newList", Text["Person.NewList"], () => ListCreated.InvokeAsync(), "people"),
        new("people.duplicates", Text["Duplicates.find"], () => DuplicatesWanted.InvokeAsync(), "copy", StartsGroup: true)
    ];

    /// <summary>The same person stays the same row, wherever it stands.</summary>
    private static readonly IEqualityComparer<Entry> SamePerson =
        EqualityComparer<Entry>.Create((one, other) => one?.Contact?.ContactId == other?.Contact?.ContactId, entry => entry.Contact?.ContactId.GetHashCode() ?? 0);

    private sealed record Entry(int Position, ContactSummary? Contact);

    private string Title => Contacts.Addresses is not null ? Text["Favourites"] : Contacts.Books.FirstOrDefault(book => book.Id == Contacts.BookId) is not { } book ? Text["Person.All"]
        : book.Kind is "collected" or "directory" ? Text[$"Person.Kind.{book.Kind}"] : book.Name;

    /// <summary>The first row of each letter shows it.</summary>
    private Dictionary<int, string> Initials => Contacts.Letters.ToDictionary(entry => entry.Value, entry => entry.Key);

    public ValueTask FocusTitleAsync() => title.FocusAsync();

    public async ValueTask DisposeAsync()
    {
        Contacts.Changed -= Refresh;
        Contacts.ListChanged -= ReadAgain;
        if (script is not null)
        {
            await script.DisposeAsync();
        }
    }

    protected override void OnInitialized()
    {
        Contacts.Changed += Refresh;
        Contacts.ListChanged += ReadAgain;
        script = new(Browser, "./Components/Contacts/ContactList.razor.js");
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void ReadAgain() => _ = InvokeAsync(async () =>
    {
        if (rows is not null)
        {
            await rows.RefreshDataAsync();
        }

        StateHasChanged();
    });

    private async ValueTask<ItemsProviderResult<Entry>> ReadAsync(ItemsProviderRequest request)
    {
        var (contacts, total) = await Contacts.ReadAsync(request.StartIndex, Math.Max(1, request.Count), request.CancellationToken);
        return new([.. contacts.Select((contact, index) => new Entry(request.StartIndex + index, contact))], total);
    }

    private async Task JumpAsync(int position) => await script!.RunAsync("jump", host, position * RowHeight);

    /// <summary>What tells two people of the same name apart.</summary>
    private string? SecondLineOf(ContactSummary contact) => contact.Kind == "list" ? Text.Format("Person.MemberCount", contact.MemberCount ?? 0)
        : contact.Email is { } address && address != contact.DisplayName ? address : contact.Company ?? contact.Phone;
}
