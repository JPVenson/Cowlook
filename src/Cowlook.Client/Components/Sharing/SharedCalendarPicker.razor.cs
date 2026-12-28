using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Finds what a colleague shares and adds it: a calendar, a list of tasks or an address book.</summary>
public sealed partial class SharedCalendarPicker
{
    private IReadOnlyList<MailAddress> owner = [];
    private Offer? found;
    private string? problem;
    private bool isBusy;
    private RecipientField? field;

    [Inject] private ISharingService Sharing { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid AccountId { get; set; }

    /// <summary>Look for address books instead of calendars.</summary>
    [Parameter] public bool IsForBooks { get; set; }

    /// <summary>Whose calendars to look for at once, as the link in a message says.</summary>
    [Parameter] public string? Owner { get; set; }

    protected override Task OnInitializedAsync() => string.IsNullOrWhiteSpace(Owner) ? Task.CompletedTask : LookAsync([new(null, Owner.Trim())]);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && owner.Count == 0 && field is not null)
        {
            await field.FocusAsync();
        }
    }

    /// <summary>One colleague at a time. The last one counts.</summary>
    private async Task LookAsync(IReadOnlyList<MailAddress> people)
    {
        (owner, found, problem) = (people.Count == 0 ? [] : [people[^1]], null, null);
        if (owner is not [var person])
        {
            return;
        }

        isBusy = true;
        var (offer, code) = await FindAsync(person.Address);
        if (owner is [var still] && still == person)
        {
            (isBusy, found, problem) = (false, offer, code is not null ? Text.SharingProblem(code, person.Address) : null);
        }
    }

    private async Task<(Offer? Offer, string? Problem)> FindAsync(string address)
    {
        if (IsForBooks)
        {
            var books = await Sharing.FindSharedBooksAsync(AccountId, address);
            return (books.Value is { } shared ? new(shared.Owner, shared.Name, [.. shared.Items.Select(book => new OfferedItem(book.Key, book.Name, book.CanWrite ? "write" : "read", book.IsAdded))]) : null, books.Problem);
        }

        var calendars = await Sharing.FindSharedAsync(AccountId, address);
        return (calendars.Value is { } list ? new(list.Owner, list.Name, [.. list.Items.Select(calendar => new OfferedItem(calendar.Key, calendar.Name, calendar.Access, calendar.IsAdded))]) : null, calendars.Problem);
    }

    private async Task AddAsync(OfferedItem item)
    {
        // The button stays where it is, so that whoever uses the keyboard does not lose their place.
        if (isBusy || item.IsAdded)
        {
            return;
        }

        (isBusy, problem) = (true, null);
        var list = found!;
        var code = IsForBooks ? (await Sharing.AddSharedBookAsync(AccountId, list.Owner, item.Key)).Problem : (await Sharing.AddSharedAsync(AccountId, list.Owner, item.Key)).Problem;
        isBusy = false;
        problem = code is not null ? Text.SharingProblem(code, null) : null;
        if (problem is null && found == list)
        {
            found = list with { Items = [.. list.Items.Select(other => other == item ? other with { IsAdded = true } : other)] };
        }
    }

    private sealed record Offer(string Owner, string? Name, IReadOnlyList<OfferedItem> Items);

    /// <param name="Access">What the person may do with it: <c>read</c>, <c>write</c> or, for a calendar, <c>freeBusy</c>.</param>
    private sealed record OfferedItem(string Key, string Name, string Access, bool IsAdded);
}
