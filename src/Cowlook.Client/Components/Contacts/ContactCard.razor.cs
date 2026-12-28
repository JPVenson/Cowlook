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
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public ContactDetail Contact { get; set; } = default!;
    [Parameter] public EventCallback<IReadOnlyList<MailAddress>> Write { get; set; }
    [Parameter] public EventCallback Edited { get; set; }
    [Parameter] public EventCallback Deleted { get; set; }

    private ContactSummary Summary => Contact.Summary;
    private bool IsList => Summary.Kind == "list";
    private AddressBookSummary? Book => Contacts.Books.FirstOrDefault(book => book.Id == Summary.AddressBookId);
    private string Position => string.Join(" · ", new[] { Contact.JobTitle, Contact.Company }.Where(text => !string.IsNullOrEmpty(text) && text != Summary.DisplayName));

    /// <summary>Who gets a message: the preferred address, or everybody of a list.</summary>
    private IReadOnlyList<MailAddress> People => IsList
        ? [.. Contact.Members.Where(member => member.Address is not null).Take(MostRecipients).Select(member => new MailAddress(member.Name, member.Address!))]
        : Summary.Email is { } address ? [new(Summary.DisplayName == address ? null : Summary.DisplayName, address)] : [];

    private IEnumerable<(string Label, string Value)> Facts => new (string, string?)[]
    {
        ("Person.Company", Contact.Company), ("Person.Department", Contact.Department), ("Person.JobTitle", Contact.JobTitle), ("Person.Nickname", Contact.Nickname),
        ("Person.Categories", string.Join(", ", Contact.Categories)), ("Person.Notes", Contact.Notes), ("Person.Book", BookName), ("Person.ChangedAt", Contact.ChangedAt?.ToLocalTime().ToString("g", Text.Culture))
    }.Where(fact => !string.IsNullOrWhiteSpace(fact.Item2)).Select(fact => (fact.Item1, fact.Item2!));

    private string? BookName => Book is { Kind: "collected" or "directory" } special ? Text[$"Person.Kind.{special.Kind}"] : Book?.Name;

    public ValueTask FocusAsync() => name.FocusAsync();

    private string Describe(string? label, string use, bool isPreferred) => $"{label ?? Text[$"Person.Use.{use}"]}{(isPreferred ? $", {Text["Person.Preferred"]}" : "")}";
}
