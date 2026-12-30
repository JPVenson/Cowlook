using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>Picks people out of the address books, several at once. What was ticked stays while somebody looks for the next one.</summary>
public sealed partial class PeopleDialog
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<Guid, ContactSummary> chosen = [];
    private string search = "";
    private Guid book;
    private ContactWindow? window;
    private bool hasFailed, isBusy;
    private int turn;
    private ElementReference input;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The addresses of everybody who was ticked. A distribution list is all its members.</summary>
    [Parameter] public EventCallback<IReadOnlyList<MailAddress>> Chosen { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Whoever has no address cannot get anything.</summary>
    private IReadOnlyList<ContactSummary> Rows => [.. window?.Items.Where(contact => contact.Kind == "list" || contact.Email is not null) ?? []];

    protected override Task OnInitializedAsync() => Task.WhenAll(Contacts.Books.Count == 0 ? Contacts.LoadBooksAsync() : Task.CompletedTask, LoadAsync());

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await input.FocusAsync();
        }
    }

    private string DescriptionOf(ContactSummary contact) => contact.Kind == "list"
        ? Text.Format("PeopleDialog.members", contact.MemberCount ?? 0) : string.Join(" · ", new[] { contact.Email, contact.Company }.Where(part => !string.IsNullOrEmpty(part)));

    private async Task SearchAsync(ChangeEventArgs args)
    {
        search = args.Value as string ?? "";
        var mine = ++turn;
        await Task.Delay(TypingPause);
        if (mine == turn)
        {
            await LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        var mine = ++turn;
        var found = await Contacts.BrowseAsync(book == Guid.Empty ? null : book, search);
        if (mine == turn)
        {
            (window, hasFailed) = (found ?? window, found is null);
        }
    }

    private void Toggle(ContactSummary contact)
    {
        if (!chosen.Remove(contact.ContactId))
        {
            chosen[contact.ContactId] = contact;
        }
    }

    private async Task ConfirmAsync()
    {
        isBusy = true;
        await Chosen.InvokeAsync(await Contacts.ResolveAsync([.. chosen.Values]));
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Escape" => Closed.InvokeAsync(),
        "Enter" when chosen.Count > 0 && !isBusy => ConfirmAsync(),
        _ => Task.CompletedTask
    };
}
