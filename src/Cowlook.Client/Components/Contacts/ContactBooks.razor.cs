using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Contacts;

public sealed partial class ContactBooks : IDisposable
{
    private bool asksForName;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>With null for everybody.</summary>
    [Parameter] public EventCallback<Guid?> Select { get; set; }

    public void Dispose() => Contacts.Changed -= Refresh;

    protected override void OnInitialized() => Contacts.Changed += Refresh;

    private async Task CreateAsync(string name)
    {
        asksForName = false;
        await Contacts.CreateBookAsync(name);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    /// <summary>These two have names of the server that only an administrator would recognise.</summary>
    private string NameOf(AddressBookSummary book) => book.Kind is "collected" or "directory" ? Text[$"Person.Kind.{book.Kind}"] : book.Name;
}
