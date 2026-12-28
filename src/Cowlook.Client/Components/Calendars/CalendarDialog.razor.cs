using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// Adds a calendar: a new one, one from the web, or those of another server, or puts the events of a file into one (specs/ui-05, section
/// 3.6). It stays open until the server has read what was entered, and says what is wrong with it.
/// </summary>
public sealed partial class CalendarDialog
{
    /// <summary>The server takes no more for a calendar.</summary>
    private const int MaxFileBytes = 10 * 1024 * 1024;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Set to give an existing source another address or password.</summary>
    [Parameter] public CalendarSourceSummary? Source { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Set to begin with the calendars of this colleague.</summary>
    [Parameter] public string? Colleague { get; set; }

    private readonly Guid id = Guid.CreateVersion7();
    private string kind = "own", address = "", name = "", userName = "", password = "";
    private string? problem;
    private bool isBusy, isGone, isRefused, focuses = true;
    private ElementReference addressInput, nameInput, userInput, passwordInput, closeButton;
    private IBrowserFile? file;
    private Guid target;
    private CalendarImportResponse? result;

    private string Title => Text[Source is null ? "Calendar.AddCalendar" : kind == "web" ? "Calendar.Source.changeAddress" : "Calendar.Source.changePassword"];

    private IReadOnlyList<string> Kinds => [.. Service.Accounts.Any(account => account.CanCreateCalendars) ? ["own"] : Array.Empty<string>(), .. Service.SharingAccount is null ? Array.Empty<string>() : ["colleague"], "web", "server", .. Targets.Count == 0 ? Array.Empty<string>() : ["file"]];

    private IReadOnlyList<CalendarSummary> Targets => [.. Service.Calendars.Where(calendar => calendar.CanWrite)];

    private bool IsComplete => kind switch
    {
        "own" => name.Trim().Length != 0,
        "web" => address.Trim().Length != 0,
        "file" => file is not null,
        "colleague" => false, // It has buttons of its own.
        _ => (Source is not null || address.Trim().Length != 0) && userName.Trim().Length != 0 && password.Length != 0
    };

    public void Dispose() => isGone = true;

    protected override void OnInitialized() => (kind, userName) = (Source?.Kind ?? (Colleague is not null && Service.SharingAccount is not null ? "colleague" : Kinds[0]), Source?.UserName ?? "");

    private void TakeFile(InputFileChangeEventArgs args) => (file, result, problem) = (args.File, null, null);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focuses)
        {
            focuses = false;
            if (kind == "colleague")
            {
                return;
            }

            await (result is not null || kind == "file" ? closeButton : kind == "own" ? nameInput : kind == "web" || (Source is null && !isRefused) ? addressInput : userName.Length == 0 ? userInput : passwordInput).FocusAsync();
        }
    }

    /// <summary>The focus stays at the choice, so that the arrow keys can go on.</summary>
    private void Choose(string choice) => (kind, problem, result, target) = (choice, null, null, Service.DefaultCalendar?.Id ?? (Targets is [var first, ..] ? first.Id : default));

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

    private async Task ImportAsync()
    {
        string? code;
        try
        {
            using var content = new MemoryStream();
            await using var stream = file!.OpenReadStream(MaxFileBytes);
            await stream.CopyToAsync(content);
            (result, code) = await Service.ImportAsync(target, content.ToArray(), part =>
            {
                result = part;
                StateHasChanged();
            });
        }
        catch (IOException)
        {
            // Too large, or it cannot be read any more.
            code = file!.Size > MaxFileBytes ? ProblemCodes.LimitExceeded : ProblemCodes.NoCalendar;
        }

        if (!isGone)
        {
            (isBusy, focuses, problem) = (false, true, code is null ? null : result is not null ? Text["Calendar.Import.stopped"] : Text.SourceProblem(code, "file"));
            StateHasChanged();
        }
    }

    private string Describe(CalendarImportResponse done) => done.Next is { } next ? Text.Say("Import.progress", Text.Number(next), Text.Number(done.Total))
        : done.Total == 0 ? Text["Calendar.Import.none"]
        : string.Join(' ', new (string Key, int Count)[] { ("created", done.Created), ("existing", done.Existing), ("failed", done.Failed) }
            .Where(part => part.Count > 0).Select(part => Text.Say(part.Count == 1 ? $"Import.{part.Key}.1" : $"Import.{part.Key}", Text.Number(part.Count))));

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
