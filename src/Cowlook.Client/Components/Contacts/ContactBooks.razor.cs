using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Contacts;

public sealed partial class ContactBooks : IDisposable
{
    private Question? asking;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>With null for everybody.</summary>
    [Parameter] public EventCallback<Guid?> Select { get; set; }

    /// <summary>Somebody wants to say who may use an address book.</summary>
    [Parameter] public EventCallback<AddressBookSummary> Shared { get; set; }

    /// <summary>Somebody wants to add one of a colleague.</summary>
    [Parameter] public EventCallback SharedWanted { get; set; }

    /// <summary>Somebody wants to take contacts from a file.</summary>
    [Parameter] public EventCallback ImportWanted { get; set; }

    private IReadOnlyList<MenuItem> AddItems =>
    [
        new("people.book.new", Text["Person.NewBook"], AskForName, "book"),
        .. Contacts.SharingAccount is null ? Array.Empty<MenuItem>() : [new("people.book.addShared", Text["Share.book.add"], () => SharedWanted.InvokeAsync(), "people")],
        new("people.import", Text["Person.Import"], () => ImportWanted.InvokeAsync(), "upload", IsDisabled: !Contacts.Books.Any(book => book.CanWrite), StartsGroup: true)
    ];

    public void Dispose() => Contacts.Changed -= Refresh;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Parameter] public EventCallback FavouritesSelected { get; set; }

    protected override void OnInitialized() => Contacts.Changed += Refresh;

    private List<MenuItem> ItemsOf(AddressBookSummary book)
    {
        var items = new List<MenuItem>();
        if (book.CanRename)
        {
            items.Add(new("people.book.rename", Text["Person.RenameBook"], () => Ask(new(Text["Person.RenameBook"], Text["Rename"], book.Name, null, name => Contacts.RenameBookAsync(book.Id, name))), "compose"));
        }

        if (book.CanWrite && book.Kind is "personal" or "shared")
        {
            items.Add(new("people.book.default", Text[book.IsDefault ? "Person.IsDefaultBook" : "Person.DefaultBook"], () => Contacts.ChooseBookAsync(book.Id), IsChecked: book.IsDefault, IsDisabled: book.IsDefault));
        }

        if (book.CanShare)
        {
            items.Add(new("people.book.share", Text["Share.menu"], () => Shared.InvokeAsync(book), "people"));
        }

        if (book.Kind != "directory")
        {
            items.Add(MenuItem.ForFile("people.book.export", Text["Person.Export"], Contacts.GetExportAddress(book.Id)));
        }

        if (book.CanLeave)
        {
            items.Add(new("people.book.leave", Text["Share.leave"], () => Ask(new(Text["Share.leave"], Text["Share.leave"], null, Text.Format("Share.leave.question", book.Name, book.Owner), _ => Contacts.DeleteBookAsync(book.Id))), "trash", StartsGroup: true));
        }
        else if (book.CanDelete)
        {
            items.Add(new("people.book.delete", Text["Person.DeleteBook"], () => Ask(new(Text["Person.DeleteBook"], Text["Delete"], null, Text.Format("Person.DeleteBookQuestion", book.Name, book.ContactCount), _ => Contacts.DeleteBookAsync(book.Id))), "trash", StartsGroup: true));
        }

        return items;
    }

    private Task AskForName() => Ask(new(Text["Person.NewBook"], Text["Create"], "", null, name => Contacts.CreateBookAsync(name)));

    private Task AskForNameIn(Guid accountId) => Ask(new(Text["Person.NewBook"], Text["Create"], "", null, name => Contacts.CreateBookAsync(name, accountId)));

    private Task Ask(Question question)
    {
        asking = question;

        // A menu calls this, and that alone does not draw the pane again.
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task AnswerAsync(string value)
    {
        var question = asking!;
        asking = null;
        await question.Answer(value);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    /// <summary>These two have names of the server that only an administrator would recognise.</summary>
    private string NameOf(AddressBookSummary book) => book.Kind is "collected" or "directory" ? Text[$"Person.Kind.{book.Kind}"] : book.Name;

    /// <param name="Value">What the field begins with, or null for a question without a field.</param>
    private sealed record Question(string Title, string Confirm, string? Value, string? Message, Func<string, Task<bool>> Answer);
}
