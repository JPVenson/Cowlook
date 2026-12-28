using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Finds what a colleague shares and adds it, a calendar as well as a list of tasks.</summary>
public sealed partial class SharedCalendarPicker
{
    private IReadOnlyList<MailAddress> owner = [];
    private SharedCalendarList? found;
    private string? problem;
    private bool isBusy;
    private RecipientField? field;

    [Inject] private ISharingService Sharing { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid AccountId { get; set; }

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
        var answer = await Sharing.FindSharedAsync(AccountId, person.Address);
        if (owner is [var still] && still == person)
        {
            (isBusy, found, problem) = (false, answer.Value, answer.Problem is { } code ? Text.SharingProblem(code, person.Address) : null);
        }
    }

    private async Task AddAsync(SharedCalendar calendar)
    {
        // The button stays where it is, so that whoever uses the keyboard does not lose their place.
        if (isBusy || calendar.IsAdded)
        {
            return;
        }

        (isBusy, problem) = (true, null);
        var list = found!;
        var answer = await Sharing.AddSharedAsync(AccountId, list.Owner, calendar.Key);
        isBusy = false;
        problem = answer.Problem is { } code ? Text.SharingProblem(code, null) : null;
        if (problem is null && found == list)
        {
            found = list with { Items = [.. list.Items.Select(item => item == calendar ? item with { IsAdded = true } : item)] };
        }
    }
}
