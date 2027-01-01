using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// Asks what of the calendar goes on paper, shows the sheets and hands them to the browser (specs/ui-05, section 4.5). What nobody has
/// chosen follows from the rest: the last day from the first, the hours from the events, the sides of the paper from the view.
/// </summary>
public sealed partial class PrintDialog
{
    private static readonly (CalendarView View, string Key)[] Views =
    [
        (CalendarView.Day, "Calendar.View.day"), (CalendarView.WorkWeek, "Calendar.View.workWeek"), (CalendarView.Week, "Calendar.View.week"),
        (CalendarView.Month, "Calendar.View.month"), (CalendarView.Agenda, "Calendar.Print.list")
    ];

    private CalendarView view;
    private DateOnly from, to;
    private int firstHour = 8, lastHour = 17, asked;
    private bool hasOwnHours, hasOwnSides, isLandscape, showsPlaces = true, isColoured = true, isCut;
    private IReadOnlyList<PrintPage> pages = [];
    private CalendarRange? range;
    private string? html;
    private ElementReference first;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>What is on the screen, as the first proposal.</summary>
    [Parameter, EditorRequired] public CalendarView View { get; set; }
    [Parameter, EditorRequired] public DateOnly From { get; set; }

    /// <summary>Inclusive.</summary>
    [Parameter, EditorRequired] public DateOnly To { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private DayOfWeek FirstDay => Settings.Calendar.FirstDay(Text.Culture);
    private bool IsReady => html is not null && range is { HasFailed: false };

    /// <summary>A list takes as many sheets as it needs, which only the browser knows.</summary>
    private string Caption => range is null ? Text["Calendar.Loading"] : view == CalendarView.Agenda ? Text["Calendar.Print.preview"] : pages.Count == 1 ? Text["Calendar.Print.pages.1"] : Text.Say("Print.pages", pages.Count);

    protected override Task OnInitializedAsync()
    {
        (view, from, to) = (View, From, To);
        isLandscape = IsWide(view);
        return LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await first.FocusAsync();
        }
    }

    private static bool IsWide(CalendarView view) => view is not (CalendarView.Day or CalendarView.Agenda);

    private string NameOf(int hour) => hour == 24 && Text.Time(default).StartsWith("00", StringComparison.Ordinal) ? "24:00" : Text.Time(new DateTime(2000, 1, 1).AddHours(hour));

    private async Task LoadAsync()
    {
        var number = ++asked;
        pages = PrintPlan.Divide(view, from, to, FirstDay, Settings.Calendar.WorkDays, out isCut);
        range = null;
        var found = await Service.ReadRangeAsync(pages[0].Days[0], pages[^1].Days[^1].AddDays(1));
        if (number != asked)
        {
            return;
        }

        range = Service.Filter is { IsOn: true } filter ? found with { Items = [.. found.Items.Where(item => filter.Matches(item.Event))] } : found;
        if (!hasOwnHours)
        {
            (firstHour, lastHour) = PrintPlan.ProposeHours([.. pages.SelectMany(page => page.Days)], range.Items, Settings.Calendar);
        }

        Draw();
    }

    /// <param name="changed">Only there so that a choice and its effect fit in one expression.</param>
    private void Draw(bool changed = false)
    {
        if (range is null)
        {
            return;
        }

        html = CalendarPrint.Create(Text, new(new(view, firstHour, lastHour, isLandscape, showsPlaces, isColoured), pages, range.Items,
            string.IsNullOrWhiteSpace(Session.DisplayName) ? Session.MailboxAddress : Session.DisplayName,
            [.. Service.Calendars.Where(calendar => calendar.IsVisible).Select(calendar => calendar with { Name = Accounts.NameIn(calendar.AccountId, calendar.Name) })],
            Settings.Calendar, Service.Filter.IsOn));
    }

    private Task ChooseViewAsync(ChangeEventArgs args)
    {
        view = Enum.TryParse<CalendarView>(args.Value as string, out var chosen) ? chosen : view;
        isLandscape = hasOwnSides ? isLandscape : IsWide(view);
        to = PrintPlan.EndFrom(view, from, FirstDay);
        return LoadAsync();
    }

    private Task TakeDateAsync(ChangeEventArgs args, bool isFirst)
    {
        if (!DateOnly.TryParseExact(args.Value as string, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date.Year is < 1900 or > 2999)
        {
            return Task.CompletedTask;
        }

        // Another first day means other days, not more of them.
        (from, to) = isFirst ? (date, PrintPlan.Divide(view, from, to, FirstDay, Settings.Calendar.WorkDays, out _).Count == 1 && view != CalendarView.Agenda
            ? PrintPlan.EndFrom(view, date, FirstDay) : date.AddDays(to.DayNumber - from.DayNumber)) : (date < from ? date : from, date);
        return LoadAsync();
    }

    private void TakeHour(ChangeEventArgs args, bool isFirst)
    {
        if (!int.TryParse(args.Value as string, NumberStyles.None, CultureInfo.InvariantCulture, out var hour))
        {
            return;
        }

        hasOwnHours = true;
        (firstHour, lastHour) = isFirst ? (hour, Math.Max(lastHour, hour + 1)) : (Math.Min(firstHour, hour - 1), hour);
        Draw();
    }

    private void TakeSides(ChangeEventArgs args)
    {
        (hasOwnSides, isLandscape) = (true, args.Value as string == "landscape");
        Draw();
    }

    private async Task PrintAsync()
    {
        if (!IsReady)
        {
            return;
        }

        // Browsers propose it as the name of a file.
        var title = view == CalendarView.Month && pages.Count > 1
            ? $"{Text.RangeTitle(view, pages[0].Anchor, pages[0].Days)} – {Text.RangeTitle(view, pages[^1].Anchor, pages[^1].Days)}"
            : Text.RangeTitle(view, pages[0].Anchor, [.. pages.SelectMany(page => page.Days)]);
        await using var printer = new ScriptModule(Script, "./Components/Mail/MessageCard.razor.js");
        await printer.RunAsync("print", html, title, null);
        await Closed.InvokeAsync();
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
