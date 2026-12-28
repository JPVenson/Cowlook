using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// Adds a calendar: a new one, one from the web, or those of another server (specs/ui-05, section 3.6). It stays open until the server
/// has read what was entered, and says what is wrong with it.
/// </summary>
public sealed partial class CalendarDialog
{
    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Set to give an existing source another address or password.</summary>
    [Parameter] public CalendarSourceSummary? Source { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private readonly Guid id = Guid.CreateVersion7();
    private string kind = "own", address = "", name = "", userName = "", password = "";
    private string? problem;
    private bool isBusy, isGone, isRefused, focuses = true;
    private ElementReference addressInput, nameInput, userInput, passwordInput;

    private string Title => Text[Source is null ? "Calendar.AddCalendar" : kind == "web" ? "Calendar.Source.changeAddress" : "Calendar.Source.changePassword"];

    private IReadOnlyList<string> Kinds => Service.Accounts.Any(account => account.CanCreateCalendars) ? ["own", "web", "server"] : ["web", "server"];

    private bool IsComplete => kind switch
    {
        "own" => name.Trim().Length != 0,
        "web" => address.Trim().Length != 0,
        _ => (Source is not null || address.Trim().Length != 0) && userName.Trim().Length != 0 && password.Length != 0
    };

    public void Dispose() => isGone = true;

    protected override void OnInitialized() => (kind, userName) = (Source?.Kind ?? Kinds[0], Source?.UserName ?? "");

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focuses)
        {
            focuses = false;
            await (kind == "own" ? nameInput : kind == "web" || (Source is null && !isRefused) ? addressInput : userName.Length == 0 ? userInput : passwordInput).FocusAsync();
        }
    }

    /// <summary>The focus stays at the choice, so that the arrow keys can go on.</summary>
    private void Choose(string choice) => (kind, problem) = (choice, null);

    private async Task ConfirmAsync()
    {
        if (isBusy || !IsComplete)
        {
            return;
        }

        (isBusy, problem) = (true, null);
        var code = kind == "own"
            ? await Service.CreateCalendarAsync(name.Trim(), Swatch.Suggest(Service.Calendars.Select(calendar => calendar.Color))) ? null : EventResult.NoAnswer
            : Source is { } source
                ? await Service.ChangeSourceAsync(source.Id, kind == "web" ? new(Address: address.Trim()) : new(UserName: userName.Trim(), Password: password))
                : await Service.AddSourceAsync(id, kind, address.Trim(), kind == "web" && name.Trim() is { Length: > 0 } chosen ? chosen : null, kind == "server" ? userName.Trim() : null, kind == "server" ? password : null);
        if (isGone)
        {
            return;
        }

        isBusy = false;
        if (code is null)
        {
            await Closed.InvokeAsync();
            return;
        }

        isRefused = code == ProblemCodes.CredentialsRefused;
        problem = kind == "own" ? Text["Calendar.Add.failed"] : Text.SourceProblem(code, kind);
        focuses = true;
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
