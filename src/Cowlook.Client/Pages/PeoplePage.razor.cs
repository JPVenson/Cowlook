using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Contacts;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Pages;

/// <summary>Address books, their people, and one person. Where there is no room for both, the person takes the place of the list.</summary>
public sealed partial class PeoplePage : IDisposable
{
    private bool showsBooks, isDeleting, opensShared, isImporting, findsDuplicates;
    private AddressBookSummary? sharedBook;
    private string? colleague;
    private ContactForm? form;
    private ContactDetail? edited;
    private Guid? bookId, droppedInto;
    private string? formProblem;
    private ContactList? list;
    private ContactCard? card;
    private SearchField? searchBox;
    private ElementReference booksButton, booksClose;
    private Func<ValueTask>? focusAfterRender;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    /// <summary>A colleague who shares an address book, as the link in a message says.</summary>
    [SupplyParameterFromQuery(Name = "share")] private string? WantedShare { get; set; }

    private bool IsDetailOpen => form is not null || Contacts.Selected is not null;

    /// <summary>The form holds something that would be lost.</summary>
    private bool IsDirty => form is not null && (edited is { } seen ? form.ToChange(seen) is not null
        : form.HasName || form.Photo is not null || form.Members.Count > 0 || form.Notes.Length > 0 || form.JobTitle.Length > 0 || form.Phones.Exists(line => line.Text.Length > 0)
            || form.WebAddresses.Exists(line => line.Text.Length > 0) || form.Addresses.Exists(address => address.ToAddress() is not null) || form.BirthDay is not null || form.BirthYear is not null);

    public void Dispose()
    {
        Contacts.Changed -= Refresh;
        Contacts.Leave();
        Shell.Leave(this);
        Shell.Cover(this, false);
    }

    protected override Task OnInitializedAsync()
    {
        Contacts.Changed += Refresh;
        Shell.Enter(this, ShortcutAsync);
        return OpenAsync();
    }

    protected override void OnParametersSet()
    {
        if (WantedShare is { } owner)
        {
            Navigation.NavigateTo("people", replace: true);
            OpenShared(owner);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        Shell.Cover(this, showsBooks);
        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private async Task OpenAsync()
    {
        var person = Contacts.NewPerson;
        Contacts.NewPerson = null;
        await Contacts.OrderAsync(Settings.SortsByFirstName);
        await Contacts.OpenAsync();
        if (person is not null)
        {
            (form, edited, bookId, formProblem) = (ContactForm.From(person), null, Contacts.TargetBook?.Id, null);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void Share(AddressBookSummary book) => (showsBooks, sharedBook) = (false, book);

    /// <summary>The dialog waits until it is known whether the server of the address books can share.</summary>
    private void OpenShared(string? owner) => (showsBooks, opensShared, colleague) = (false, true, owner);

    private void OpenImport() => OpenDropped(null);

    private void OpenDropped(Guid? into) => (showsBooks, isImporting, droppedInto) = (false, true, into);

    private void CloseSharing() => (sharedBook, opensShared, colleague) = (null, false, null);

    private Task ShowAsync(Guid? id)
    {
        showsBooks = false;
        Contacts.CloseSelected();
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        return Contacts.ShowAsync(id, Contacts.Search);
    }

    private Task ShowFavouritesAsync()
    {
        showsBooks = false;
        Contacts.CloseSelected();
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        return Contacts.ShowAsync(null, Contacts.Search, AddressesOfFavourites);
    }

    /// <summary>Somebody has a star now or lost it. The person who is open stays open.</summary>
    private Task FollowFavouritesAsync() => Contacts.Addresses is null ? Task.CompletedTask
        : Contacts.ShowAsync(null, Contacts.Search, Settings.FavouritePeople.Count == 0 ? null : AddressesOfFavourites);

    private IReadOnlyList<string> AddressesOfFavourites => [.. Settings.FavouritePeople.Select(person => person.Address)];

    private Task SearchAsync(string text) => Contacts.ShowAsync(Contacts.BookId, text, Contacts.Addresses);

    private Task OpenAsync(ContactSummary contact)
    {
        isDeleting = false;
        focusAfterRender = () => card?.FocusAsync() ?? ValueTask.CompletedTask;
        return Contacts.SelectAsync(contact);
    }

    private Task BackAsync()
    {
        Contacts.CloseSelected();
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        return Task.CompletedTask;
    }

    private Task Create()
    {
        (form, edited, bookId, formProblem) = (new(), null, Contacts.TargetBook?.Id, null);
        return Task.CompletedTask;
    }

    private Task CreateList()
    {
        (form, edited, bookId, formProblem) = (new() { IsList = true }, null, Contacts.TargetBook?.Id, null);
        StateHasChanged();
        return Task.CompletedTask;
    }

    private void Edit() => (form, edited, formProblem) = (ContactForm.From(Contacts.Selected!), Contacts.Selected, null);

    private void CloseForm()
    {
        (form, edited, formProblem) = (null, null, null);
        Contacts.ForgetProblem();
        focusAfterRender = () => Contacts.Selected is null ? list?.FocusTitleAsync() ?? ValueTask.CompletedTask : card?.FocusAsync() ?? ValueTask.CompletedTask;
    }

    /// <summary>Shows the contact as it will be. If the server refuses it, the form comes back with everything that was typed.</summary>
    private async Task SaveAsync(bool overwrites)
    {
        var (mine, seen, book) = (form!, edited, bookId);
        (form, edited, formProblem, isDeleting) = (null, null, null, false);
        focusAfterRender = () => card?.FocusAsync() ?? ValueTask.CompletedTask;
        var isStored = seen is null ? book is { } target && await Contacts.CreateAsync(target, mine.ToDraft())
            : mine.ToChange(seen) is not { } change || await Contacts.ChangeAsync(seen, change, overwrites);
        if (!isStored && form is null)
        {
            (form, edited, bookId, formProblem) = (mine, seen, book, Contacts.Problem ?? "offline");
        }
    }

    private async Task DeleteAsync()
    {
        if (Contacts.Selected is not { Summary: var contact } || !await Shell.ConfirmAsync(Text["Person.Delete"], Text.Format("Person.DeleteQuestion", contact.DisplayName), Text["Delete"]))
        {
            return;
        }

        isDeleting = true;
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        await Contacts.DeleteAsync(contact);
    }

    private async Task WriteAsync(IReadOnlyList<MailAddress> people)
    {
        // The form for messages is part of the mail page.
        Navigation.NavigateTo("mail");
        await Compose.ParkAsync();
        await Compose.OpenAsync(new DraftSeed("new", To: people));
    }

    /// <summary>Asks before something that would lose what was typed.</summary>
    private async Task<bool> MayLeaveAsync() => !IsDirty || await Shell.ConfirmAsync(Text["Person.Discard"], Text["Person.DiscardQuestion"], Text["Person.Discard"]);

    private async Task GuardAsync(Func<Task> work)
    {
        if (await MayLeaveAsync())
        {
            (form, edited, formProblem) = (null, null, null);
            await work();
        }
    }

    private async Task CancelAsync()
    {
        if (await MayLeaveAsync())
        {
            CloseForm();
        }
    }

    private async Task HoldAsync(LocationChangingContext context)
    {
        if (!await MayLeaveAsync())
        {
            context.PreventNavigation();
        }
    }

    private void OpenBooks()
    {
        showsBooks = true;
        focusAfterRender = () => booksClose.FocusAsync();
    }

    private void CloseBooks()
    {
        showsBooks = false;
        focusAfterRender = () => booksButton.FocusAsync();
    }

    private void CloseBooksOnEscape(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            CloseBooks();
        }
    }

    private async Task ShortcutAsync(KeyboardEventArgs args)
    {
        if (args.CtrlKey || args.MetaKey || args.AltKey)
        {
            return;
        }

        switch (args.Key)
        {
            case "/":
                await searchBox!.FocusAsync();
                break;
            case "n" when form is null && Contacts.TargetBook is not null:
                await Create();
                StateHasChanged();
                break;
            case "Delete" when form is null && Contacts.Selected is { Summary.CanEdit: true }:
                await DeleteAsync();
                break;
            case "Escape" when form is null && Contacts.Selected is not null:
                await BackAsync();
                StateHasChanged();
                break;
        }
    }
}
