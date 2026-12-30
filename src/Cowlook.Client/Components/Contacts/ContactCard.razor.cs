using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Contacts;

/// <summary>Everything that is known about one contact.</summary>
public sealed partial class ContactCard
{
    /// <summary>A message takes no more recipients at once.</summary>
    private const int MostRecipients = 100;

    private ElementReference name;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public ContactDetail Contact { get; set; } = default!;
    [Parameter] public EventCallback<IReadOnlyList<MailAddress>> Write { get; set; }
    [Parameter] public EventCallback Edited { get; set; }
    [Parameter] public EventCallback Deleted { get; set; }
    [Parameter] public EventCallback FavouritesChanged { get; set; }

    private ContactSummary Summary => Contact.Summary;
    private bool IsList => Summary.Kind == "list";
    private AddressBookSummary? Book => Contacts.Books.FirstOrDefault(book => book.Id == Summary.AddressBookId);
    private string Position => string.Join(" · ", new[] { Contact.JobTitle, Contact.Company }.Where(text => !string.IsNullOrEmpty(text) && text != Summary.DisplayName));

    /// <summary>Other address books that can take the contact. A list stays with the people it names.</summary>
    private IReadOnlyList<MenuItem> MoveItems => !Summary.CanEdit || IsList ? [] : [.. Contacts.Books.Where(book => book.CanWrite && book.Id != Summary.AddressBookId)
        .Select(book => new MenuItem("people.moveTo", Accounts.NameIn(book.AccountId, book.Kind == "collected" ? Text["Person.Kind.collected"] : book.Name), () => Contacts.MoveAsync(Summary, book)))];

    /// <summary>Who gets a message: the preferred address, or everybody of a list.</summary>
    private IReadOnlyList<MailAddress> People => IsList
        ? [.. Contact.Members.Where(member => member.Address is not null).Take(MostRecipients).Select(member => new MailAddress(member.Name, member.Address!))]
        : Summary.Email is { } address ? [new(Summary.DisplayName == address ? null : Summary.DisplayName, address)] : [];

    private IEnumerable<(string Label, string Value)> Facts => new (string, string?)[]
    {
        ("Person.Company", Contact.Company), ("Person.Department", Contact.Department), ("Person.JobTitle", Contact.JobTitle), ("Person.Nickname", Contact.Nickname),
        ("Person.Birthday", Birthday), ("Person.Categories", string.Join(", ", Contact.Categories)), ("Person.Notes", Contact.Notes), ("Person.Book", BookName), ("Person.ChangedAt", Contact.ChangedAt?.ToLocalTime().ToString("g", Text.Culture))
    }.Where(fact => !string.IsNullOrWhiteSpace(fact.Item2)).Select(fact => (fact.Item1, fact.Item2!));

    private string? BookName => Book is { Kind: "collected" or "directory" } special ? Text[$"Person.Kind.{special.Kind}"] : Book?.Name;

    private string? Birthday => Contact.Birthday is not { } birthday ? null
        : new DateOnly(birthday.Year ?? 2024, birthday.Month, birthday.Day).ToString((Text.IsGerman ? "d. MMMM" : "d MMMM") + (birthday.Year is null ? "" : " yyyy"), Text.Culture);

    /// <summary>As on an envelope: the post code stands before the town, and what is missing leaves no gap.</summary>
    private static string Lines(ContactAddress address) => string.Join('\n', new[]
    {
        address.Street, address.Extension, address.PostOfficeBox, string.Join(' ', new[] { address.PostalCode, address.City }.Where(part => !string.IsNullOrEmpty(part))), address.Region, address.Country
    }.Where(line => !string.IsNullOrEmpty(line)));

    public ValueTask FocusAsync() => name.FocusAsync();

    private async Task ToggleFavouriteAsync(string address)
    {
        await Settings.ToggleFavouriteAsync(new(address, Summary.DisplayName == address ? null : Summary.DisplayName));
        await FavouritesChanged.InvokeAsync();
    }

    private string Describe(string? label, string use, bool isPreferred) => $"{label ?? Text[$"Person.Use.{use}"]}{(isPreferred ? $", {Text["Person.Preferred"]}" : "")}";
}
