using System.Globalization;
using Cowlook.Client.Components.Common;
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

    /// <summary>The texts are written in the editor, and <see cref="html"/> counts instead of <see cref="text"/>.</summary>
    private bool isFormatted;
    private string html = "", externalHtml = "";
    private bool hasTriedPicture;

    /// <summary>Rises when the editors have to load their texts anew.</summary>
    private int version;
    private Editor? editor, externalEditor;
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

    [Inject] private ISettingsService Settings { get; set; } = default!;

    [Inject] private TimeProvider Clock { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;

    private bool HasPictures => hasTriedPicture || IsPicture(html) || (outsiders == "other" && IsPicture(externalHtml));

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

        // What was written as plain text stays that. A first reply begins as new messages do.
        isFormatted = reply.Html is not null || reply.ExternalHtml is not null || (reply.Text is null && Settings.DefaultFormat != "plainText");
        (html, externalHtml) = (reply.Html ?? ReplyMarkup.ToHtml(reply.Text), reply.ExternalHtml ?? ReplyMarkup.ToHtml(reply.ExternalText));
        hasTriedPicture = false;
        version++;
    }

    private static bool IsPicture(string markup) => markup.Contains("<img", StringComparison.OrdinalIgnoreCase);

    /// <param name="member"><c>/text</c> or <c>/externalText</c>. The server may have said something about either form of it.</param>
    private void TouchText(string member)
    {
        Touch(member);
        (failure, hasTriedPicture) = (failure?.Without(member == "/text" ? "/html" : "/externalHtml"), false);
    }

    private async Task ReadEditorsAsync()
    {
        html = editor is null ? html : await editor.ReadAsync();
        externalHtml = outsiders != "other" || externalEditor is null ? externalHtml : await externalEditor.ReadAsync();
    }

    private async Task SetFormattedAsync(bool isWanted)
    {
        if (isWanted)
        {
            // Whoever only had a look at the plain text finds the formatting again.
            html = ReplyMarkup.ToText(html) == (text ?? "") ? html : ReplyMarkup.ToHtml(text);
            externalHtml = ReplyMarkup.ToText(externalHtml) == (externalText ?? "") ? externalHtml : ReplyMarkup.ToHtml(externalText);
            version++;
        }
        else
        {
            await ReadEditorsAsync();
            (text, externalText) = (ReplyMarkup.ToText(html), ReplyMarkup.ToText(externalHtml));
        }

        isFormatted = isWanted;
        Touch();
    }

    /// <summary>The mail server sends the reply by itself and has no files for it.</summary>
    private async Task RefusePicturesAsync(Editor source, IReadOnlyList<PickedFile> files)
    {
        hasTriedPicture = true;
        foreach (var file in files)
        {
            await source.ForgetFileAsync(file.Key);
        }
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

        if (isOn && isFormatted)
        {
            await ReadEditorsAsync();
        }

        if (isOn && outsiders == "other" && string.IsNullOrWhiteSpace(isFormatted ? ReplyMarkup.ToText(externalHtml) : externalText))
        {
            // The server would take it as "the same message".
            failure = new(ProblemCodes.ValidationFailed, null, [new("/externalText", "required", "")], null, null);
            return;
        }

        isSaved = await Filters.SaveReplyAsync(new(
            !isOn ? "disabled" : hasPeriod ? "scheduled" : "alwaysEnabled", start, end, subject, isFormatted ? null : text,
            outsiders == "none" ? "none" : "all", outsiders == "other" && !isFormatted ? externalText : null, days, includePrevious,
            isFormatted ? html : null, outsiders == "other" && isFormatted ? externalHtml : null), overwrites);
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
