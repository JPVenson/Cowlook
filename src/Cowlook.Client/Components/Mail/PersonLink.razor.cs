using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>A name in a message. A click shows what can be done with this person.</summary>
public sealed partial class PersonLink
{
    private readonly string id = Guid.NewGuid().ToString("N");
    private bool isOpen, isLookedUp;
    private ContactSummary? contact;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public MailAddress Person { get; set; } = default!;
    [Parameter] public bool ShowsAddress { get; set; }
    [Parameter] public EventCallback<DraftSeed> Compose { get; set; }

    private string Name => Person.Name ?? Person.Address;

    private async Task ToggleAsync()
    {
        isOpen = !isOpen;
        if (isOpen && !isLookedUp)
        {
            // The card is there at once. Whether the person is known is told a moment later.
            contact = await Contacts.FindAsync(Person.Address);
            isLookedUp = true;
        }
    }

    private void Close() => isOpen = false;

    private Task WriteAsync()
    {
        Close();
        return Compose.InvokeAsync(new("new", To: [Person]));
    }

    private Task ShowMessagesAsync()
    {
        Close();
        Navigation.NavigateTo("mail");
        return Mail.ShowAsync(new() { Search = $"{(Text.IsGerman ? "von" : "from")}:{Person.Address}", IsEverywhere = true });
    }

    private async Task OpenContactAsync()
    {
        Close();
        if (contact is null)
        {
            Contacts.NewPerson = Person;
        }

        Navigation.NavigateTo("people");
        if (contact is not null)
        {
            await Contacts.SelectAsync(contact);
        }
    }
}
