using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class AutomaticRepliesSettingsPage : IDisposable
{
    private const string LocalFormat = "yyyy-MM-ddTHH:mm";

    private static readonly int[] Intervals = [1, 2, 3, 5, 7, 14, 30];
    private static readonly (string Value, string Label)[] Outsiders =
        [("same", "RepliesOutsideSame"), ("other", "RepliesOutsideOther"), ("none", "RepliesOutsideNone")];

    private bool isOn;
    private bool hasPeriod;
    private DateTimeOffset? start;
    private DateTimeOffset? end;
    private string? subject;
    private string? text;
    private string outsiders = "same";
    private string? externalText;
    private int days = 7;
    private string? shownEtag;
    private FilterFailure? failure;
    private bool hasConflict;
    private bool hasTwoReplies;
    private bool isSaved;

    /// <summary>The time of the reply also becomes an event.</summary>
    private bool blocksCalendar;
    private bool? hasBlocked;

    [Inject] private IFilterService Filters { get; set; } = default!;

    [Inject] private IAccountService Accounts { get; set; } = default!;

    [Inject] private ICalendarService Calendar { get; set; } = default!;

    [Inject] private TimeProvider Clock { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;

    public void Dispose()
    {
        Guard.IsDirty = false;
        Filters.Changed -= Refresh;
    }

    protected override async Task OnInitializedAsync()
    {
        Filters.Changed += Refresh;
        await Filters.LoadAsync();
        Reset();
    }

    private static string? Local(DateTimeOffset? time) => time?.ToLocalTime().ToString(LocalFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset? Parse(ChangeEventArgs args) =>
        DateTime.TryParse(args.Value as string, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time) ? new DateTimeOffset(time) : null;

    /// <summary>Follows a change from elsewhere as long as nobody has typed anything.</summary>
    private void Refresh() => _ = InvokeAsync(() =>
    {
        if (!Guard.IsDirty && !Filters.IsSaving && Filters.Reply is { } reply && reply.Etag != shownEtag)
        {
            Take(reply);
        }

        StateHasChanged();
    });

    private void Reset()
    {
        (failure, hasConflict, hasTwoReplies, blocksCalendar, Guard.IsDirty) = (null, false, false, false, false);
        if (Filters.Reply is { } reply)
        {
            Take(reply);
        }
    }

    private void Take(AutomaticReplyDocument reply)
    {
        (shownEtag, isOn, hasPeriod) = (reply.Etag, reply.Mode != "disabled", reply.Mode == "scheduled");
        (start, end, subject, text, externalText, days) = (reply.Start, reply.End, reply.Subject, reply.Text, reply.ExternalText, reply.ReplyIntervalDays);
        outsiders = reply.ExternalAudience == "none" ? "none" : reply.ExternalText is null ? "same" : "other";
    }

    /// <param name="member">What is being changed, if something may have been said about it.</param>
    private void Touch(string member = "") => (Guard.IsDirty, isSaved, hasBlocked, failure) = (true, false, null, failure?.Without(member));

    private void SetPeriod(bool isWanted)
    {
        hasPeriod = isWanted;
        if (isWanted && start is null && end is null)
        {
            // From the next full hour for a week, which is easier to correct than two empty fields.
            var now = Clock.GetLocalNow();
            start = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, now.Offset).AddHours(1);
            end = start.Value.AddDays(7);
        }

        Touch();
    }

    private string? ErrorAt(string member) => RuleErrors.At(Text, failure, member);

    private string Status(AutomaticReplyDocument reply) => reply.Status switch
    {
        "scheduled" => Text.Format("Status.scheduled", Show(reply.Start)),
        "active" when reply is { Mode: "scheduled", End: not null } => Text.Format("Status.activeUntil", Show(reply.End)),
        "active" => Text["Status.active"],
        "ended" => Text.Format("Status.ended", Show(reply.End)),
        _ => Text["Status.off"]
    };

    /// <summary>An event in the usual calendar, so that others see that the person is away.</summary>
    private async Task<bool> BlockAsync(DateTimeOffset from, DateTimeOffset to)
    {
        await Calendar.OpenAsync();
        if (Calendar.DefaultCalendar is not { } target || !TimeZoneInfo.TryFindSystemTimeZoneById(Calendar.Zone, out var zone))
        {
            return false;
        }

        var edit = EventEdit.Create(target.Id, TimeZoneInfo.ConvertTime(from, zone).DateTime, TimeZoneInfo.ConvertTime(to, zone).DateTime, isAllDay: false, Calendar.Zone, defaultReminder: null);
        edit.Title = Text["RepliesEvent"];
        edit.SetShowAs("outOfOffice");
        return (await Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft())).IsDone;
    }

    private string Show(DateTimeOffset? time) => time?.ToLocalTime().ToString("g", Text.Culture) ?? "";

    private async Task WriteAsync(bool overwrites = false, bool? includePrevious = null)
    {
        // The document behind the form follows changes of others, so the server would not notice this.
        (failure, hasConflict, hasTwoReplies) = (null, !overwrites && Filters.Reply?.Etag != shownEtag, false);
        if (hasConflict)
        {
            return;
        }

        if (isOn && outsiders == "other" && string.IsNullOrWhiteSpace(externalText))
        {
            // The server would take it as "the same message".
            failure = new(ProblemCodes.ValidationFailed, null, [new("/externalText", "required", "")], null, null);
            return;
        }

        isSaved = await Filters.SaveReplyAsync(new(
            !isOn ? "disabled" : hasPeriod ? "scheduled" : "alwaysEnabled", start, end, subject, text,
            outsiders == "none" ? "none" : "all", outsiders == "other" ? externalText : null, days, includePrevious), overwrites);
        if (isSaved)
        {
            hasBlocked = isOn && hasPeriod && blocksCalendar && start is { } from && end is { } to ? await BlockAsync(from, to) : null;
            Reset();
            return;
        }

        failure = Filters.Failure;
        hasConflict = failure?.Code == ProblemCodes.StateMismatch;
        hasTwoReplies = RuleErrors.IsAboutTwoReplies(failure);
        if (hasConflict || hasTwoReplies || failure?.Errors.Count > 0)
        {
            Filters.ForgetFailure();
        }
    }
}
