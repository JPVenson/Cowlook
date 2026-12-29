using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// Adds a calendar: a new one, one from the web, or those of another server, or puts the events of files into one (specs/ui-05, section
/// 3.6). It stays open until the server has read what was entered, and says what is wrong with it.
/// </summary>
public sealed partial class CalendarDialog
{

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Set to give an existing source another address or password.</summary>
    [Parameter] public CalendarSourceSummary? Source { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Set to begin with the calendars of this colleague.</summary>
    [Parameter] public string? Colleague { get; set; }

    /// <summary>Files were dropped, and nothing else is to be added.</summary>
    [Parameter] public bool IsForFiles { get; set; }

    /// <summary>The file, if it is known already.</summary>
    [Parameter] public LocalFile? Given { get; set; }

    /// <summary>The calendar they were dropped on.</summary>
    [Parameter] public Guid? Into { get; set; }

    private readonly Guid id = Guid.CreateVersion7();
    private string kind = "own", address = "", name = "", userName = "", password = "", region = "";
    private string? problem;
    private bool isBusy, isGone, isRefused, focuses = true;
    private ElementReference addressInput, nameInput, userInput, passwordInput, confirmButton, closeButton, regionSelect;
    private IReadOnlyList<LocalFile> files = [];
    private Guid target, account;
    private ImportProgress? progress;
    private ImportOutcome? outcome;

    private bool IsImported => outcome is { Result: not null, Problem: null };

    private string Title => Text[IsForFiles ? "Calendar.Import.title" : Source is null ? "Calendar.AddCalendar" : kind == "web" ? "Calendar.Source.changeAddress" : "Calendar.Source.changePassword"];

    private IReadOnlyList<string> Kinds => [.. Service.Accounts.Any(account => account.CanCreateCalendars) ? ["own"] : Array.Empty<string>(), .. Service.SharingAccount is null ? Array.Empty<string>() : ["colleague"], .. Service.Sources.Any(source => source.Kind == "birthdays") ? Array.Empty<string>() : ["birthdays"], "holidays", "web", "server", .. Targets.Count == 0 ? Array.Empty<string>() : ["file"]];

    /// <summary>Mailboxes whose server makes calendars.</summary>
    private IReadOnlyList<AccountSummary> Places => [.. Service.Accounts.Where(account => account.CanCreateCalendars).Select(account => Accounts.Find(account.AccountId)).OfType<AccountSummary>()];

    private IReadOnlyList<CalendarSummary> Targets => [.. Service.Calendars.Where(calendar => calendar.CanWrite)];

    private bool IsComplete => kind switch
    {
        "own" => name.Trim().Length != 0,
        "web" => address.Trim().Length != 0,
        "holidays" => region.Length != 0,
        "birthdays" => true,
        "file" => files.Count > 0,
        "colleague" => false, // It has buttons of its own.
        _ => (Source is not null || address.Trim().Length != 0) && userName.Trim().Length != 0 && password.Length != 0
    };

    public void Dispose() => isGone = true;

    protected override void OnInitialized()
    {
        Choose(Source?.Kind ?? (IsForFiles ? "file" : Colleague is not null && Service.SharingAccount is not null ? "colleague" : Kinds[0]));
        userName = Source?.UserName ?? "";
        region = SuggestRegion();
        account = Places is [var place, ..] ? place.Id : default;
        if (Given is { } file)
        {
            Take([file]);
        }
    }

    private void Take(IReadOnlyList<LocalFile> chosen) => (files, progress, outcome, focuses) = (chosen, null, null, chosen.Count > 0);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focuses)
        {
            focuses = false;
            if (kind == "colleague")
            {
                return;
            }

            await (kind == "file" ? files.Count > 0 && !IsImported ? confirmButton : closeButton : kind == "holidays" ? regionSelect : kind == "birthdays" ? confirmButton : kind == "own" ? nameInput : kind == "web" || (Source is null && !isRefused) ? addressInput : userName.Length == 0 ? userInput : passwordInput).FocusAsync();
        }
    }

    /// <summary>The focus stays at the choice, so that the arrow keys can go on.</summary>
    private void Choose(string choice) =>
        (kind, problem, files, outcome, target) = (choice, null, [], null, Into ?? Service.DefaultCalendar?.Id ?? (Targets is [var first, ..] ? first.Id : default));

    private async Task ConfirmAsync()
    {
        if (isBusy || !IsComplete)
        {
            return;
        }

        (isBusy, problem) = (true, null);
        if (kind == "file")
        {
            await ImportAsync();
            return;
        }

        var code = kind == "own"
            ? await Service.CreateCalendarAsync(name.Trim(), Swatch.Suggest(Service.Calendars.Select(calendar => calendar.Color)), account == default ? null : account) ? null : EventResult.NoAnswer
            : Source is { } source
                ? await Service.ChangeSourceAsync(source.Id, kind == "web" ? new(Address: address.Trim()) : new(UserName: userName.Trim(), Password: password))
                : kind is "holidays" or "birthdays" ? await Service.AddOwnSourceAsync(id, kind, kind == "holidays" ? region : kind,
                    kind == "holidays" ? Text.Format("Calendar.Holidays.name", NameOf(HolidayRegions.Find(region)!)) : Text["Calendar.Birthdays.name"], Text.Language)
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

    private async Task ImportAsync()
    {
        (progress, outcome) = (null, null);
        var result = await Service.ImportAsync(target, files, now =>
        {
            progress = now;
            StateHasChanged();
        });
        if (!isGone)
        {
            (isBusy, focuses, outcome) = (false, true, result);
        }
    }

    private string SuggestRegion() => (HolidayRegions.Suggest(TimeZoneInfo.Local.Id) ?? HolidayRegions.Find(Text.IsGerman ? "de" : "gb-eng"))!.Id;

    private string NameOf(HolidayRegion region) => Text.IsGerman ? region.German : region.English;

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
