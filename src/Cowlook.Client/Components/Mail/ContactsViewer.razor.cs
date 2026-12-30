using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>The contacts in an attached file, before somebody adds them. Nothing in them is a link, because anybody can write such a file.</summary>
public sealed partial class ContactsViewer
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid MessageId { get; set; }
    [Parameter, EditorRequired] public AttachmentSummary File { get; set; } = default!;

    /// <summary>For the download.</summary>
    [Parameter, EditorRequired] public string Address { get; set; } = "";
    [Parameter] public EventCallback Added { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private AttachedContacts? content;
    private bool hasFailed;
    private ElementReference close;

    protected override async Task OnInitializedAsync()
    {
        content = await Reading.GetAttachedContactsAsync(MessageId, File.PartId);
        hasFailed = content is null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await close.FocusAsync();
        }
    }

    private static string PositionOf(ContactDetail contact) => string.Join(" · ", new[] { contact.JobTitle, contact.Company }.Where(text => !string.IsNullOrEmpty(text) && text != contact.Summary.DisplayName));

    private IEnumerable<(string Label, string Value)> FactsOf(ContactDetail contact) =>
    [
        .. contact.Emails.Select(email => ("Person.Emails", email.Address)), .. contact.Phones.Select(phone => ($"Person.Kind.{phone.Kind}", phone.Number)),
        .. (contact.Addresses ?? []).Select(address => ("Person.PostalAddress", string.Join(", ", new[] { address.Street, address.PostalCode, address.City, address.Region, address.Country }.Where(part => !string.IsNullOrEmpty(part))))),
        .. (contact.WebAddresses ?? []).Select(page => ("Person.Web", page.Address)),
        .. contact.Birthday is { } day ? new[] { ("Person.Birthday", new DateOnly(day.Year ?? 2024, day.Month, day.Day).ToString((Text.IsGerman ? "d. MMMM" : "d MMMM") + (day.Year is null ? "" : " yyyy"), Text.Culture)) } : [],
        .. string.IsNullOrWhiteSpace(contact.Notes) ? Array.Empty<(string, string)>() : [("Person.Notes", contact.Notes)]
    ];

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
