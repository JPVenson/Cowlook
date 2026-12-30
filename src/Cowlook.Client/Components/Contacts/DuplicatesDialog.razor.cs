using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Contacts;

/// <summary>Contacts that are probably the same person. Somebody says which of them really are.</summary>
public sealed partial class DuplicatesDialog
{
    private List<IReadOnlyList<ContactSummary>>? groups;

    /// <summary>Whoever is not meant.</summary>
    private readonly HashSet<Guid> left = [];
    private ElementReference title;
    private bool isBusy, hasFailed;
    private int merged;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    protected override async Task OnInitializedAsync()
    {
        groups = (await Contacts.FindDuplicatesAsync())?.Select(found => found.Contacts).ToList();
        hasFailed = groups is null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await title.FocusAsync();
        }
    }

    private IReadOnlyList<ContactSummary> Chosen(IReadOnlyList<ContactSummary> group) => [.. group.Where(contact => !left.Contains(contact.ContactId))];

    private void Toggle(ContactSummary contact)
    {
        if (!left.Remove(contact.ContactId))
        {
            left.Add(contact.ContactId);
        }
    }

    private string DescriptionOf(ContactSummary contact)
    {
        var book = Contacts.Books.Count > 1 ? Contacts.Books.FirstOrDefault(book => book.Id == contact.AddressBookId) : null;
        return string.Join(" · ", new[]
        {
            contact.Email, contact.Phone, contact.Company, book is null ? null : Accounts.NameIn(book.AccountId, book.Kind == "collected" ? Text["Person.Kind.collected"] : book.Name)
        }.Where(text => !string.IsNullOrEmpty(text) && text != contact.DisplayName));
    }

    private async Task MergeAsync(IReadOnlyList<ContactSummary> group)
    {
        var chosen = Chosen(group);
        isBusy = true;
        hasFailed = !await Contacts.MergeAsync(chosen[0], [.. chosen.Skip(1)]);
        if (!hasFailed)
        {
            merged++;
            groups!.Remove(group);
        }

        isBusy = false;
    }
}
