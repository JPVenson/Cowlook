using System.Globalization;
using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Settings;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class SettingsService(
    ISettingsRepository settings, IChangeScopeRepository changes, IUnitOfWork unitOfWork, ChangePublisher publisher, UiOptions ui, TimeProvider clock) : ISettingsService
{
    private const int SchemaVersion = 1;

    public async Task<SettingsDocument> GetAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        ToDocument(await settings.GetAsync(scope, cancellationToken));

    public async Task<SettingsUpdate> UpdateAsync(PrincipalScope scope, SettingsPatch patch,
        IReadOnlyCollection<string>? ifMatch, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);

        // Taking the counter first locks out other writers, so the version compared below cannot change any more.
        var change = await changes.AdvanceAsync(scope, StateTypes.Settings, cancellationToken);
        var current = await settings.GetAsync(scope, cancellationToken);
        if (ifMatch is not null && !ifMatch.Contains("*") && !ifMatch.Contains(EtagOf(current)))
        {
            return new(IsAccepted: false, ToDocument(current));
        }

        var values = patch.Apply(current.ExplicitValues);
        if (values.Count == current.ExplicitValues.Count && !values.Except(current.ExplicitValues).Any())
        {
            // Nothing to store. Without the commit the counter stays where it was.
            return new(IsAccepted: true, ToDocument(current));
        }

        var updated = new SettingsDto(change, values);
        await settings.ReplaceAsync(scope, updated, clock.GetUtcNow(), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await publisher.PublishAsync(scope, StateTypes.Settings, cancellationToken);
        return new(IsAccepted: true, ToDocument(updated));
    }

    private static string EtagOf(SettingsDto settings) =>
        string.Create(CultureInfo.InvariantCulture, $"\"{settings.Version}\"");

    /// <summary>The colour of the organisation is the default where there is one. If the operator took it away, those who chose it see the usual one.</summary>
    private string FindAccent(IReadOnlyDictionary<string, string> values)
    {
        var usual = ui.Brand is null ? SettingsCatalog.DefaultAccent : UiInfo.OrganisationAccent;
        return values.GetValueOrDefault(SettingsCatalog.Accent, usual) is var accent && accent == UiInfo.OrganisationAccent ? usual : accent;
    }

    private SettingsDocument ToDocument(SettingsDto settings)
    {
        return new(SchemaVersion, EtagOf(settings), new ViewSettings(
            new AppearanceSettings(Value(SettingsCatalog.Theme), FindAccent(settings.ExplicitValues), bool.Parse(Value(SettingsCatalog.LightReadingPane)), Number(SettingsCatalog.MessageZoom)),
            new GeneralSettings(Value(SettingsCatalog.Language), bool.Parse(Value(SettingsCatalog.DesktopNotifications)), Value(SettingsCatalog.TimeFormat),
                Value(SettingsCatalog.DateFormat), Value(SettingsCatalog.TimeZone), bool.Parse(Value(SettingsCatalog.Shortcuts)), bool.Parse(Value(SettingsCatalog.MailNotices)),
                bool.Parse(Value(SettingsCatalog.ReminderWindow)), bool.Parse(Value(SettingsCatalog.NoticeSound)), Value(SettingsCatalog.StartPage), Value(SettingsCatalog.KeyScheme), Value(SettingsCatalog.PeopleOrder)),
            new MailSettings(
                new ListSettings(
                    Value(SettingsCatalog.Density),
                    Value(SettingsCatalog.LeadingElement),
                    Number(SettingsCatalog.PreviewLines),
                    bool.Parse(Value(SettingsCatalog.SenderFirst)),
                    Value(SettingsCatalog.RowLayout),
                    bool.Parse(Value(SettingsCatalog.Conversations)),
                    JsonSerializer.Deserialize(Value(SettingsCatalog.Highlights), CowlookJsonContext.Default.MessageHighlightArray)!),
                new ReadingPaneSettings(Value(SettingsCatalog.ReadingPanePosition)),
                new ComposeSettings(
                    Number(SettingsCatalog.UndoSeconds),
                    bool.Parse(Value(SettingsCatalog.AlwaysShowBcc)),
                    bool.Parse(Value(SettingsCatalog.RemindOfAttachments)),
                    Value(SettingsCatalog.DefaultFormat),
                    bool.Parse(Value(SettingsCatalog.SignByDefault)),
                    bool.Parse(Value(SettingsCatalog.HidesSubject)),
                    JsonSerializer.Deserialize(Value(SettingsCatalog.AccountSignatures), CowlookJsonContext.Default.AccountSignaturesArray)!,
                    Value(SettingsCatalog.Font),
                    Number(SettingsCatalog.FontSize),
                    Value(SettingsCatalog.DefaultReply)),
                new FolderSettings(Ids(SettingsCatalog.FavouriteFolders), Ids(SettingsCatalog.CollapsedFolders),
                    JsonSerializer.Deserialize(Value(SettingsCatalog.SavedSearches), CowlookJsonContext.Default.SavedSearchArray)!,
                    JsonSerializer.Deserialize(Value(SettingsCatalog.FolderColours), CowlookJsonContext.Default.FolderColourArray)!,
                    JsonSerializer.Deserialize(Value(SettingsCatalog.FavouritePeople), CowlookJsonContext.Default.FavouritePersonArray)!,
                    Words(SettingsCatalog.FavouriteCategories)),
                new ReadingSettings(Value(SettingsCatalog.MarkAsRead), Value(SettingsCatalog.AfterRemoval), Value(SettingsCatalog.Receipts),
                    Value(SettingsCatalog.ReadingOrder), bool.Parse(Value(SettingsCatalog.EmptiesTrash))),
                new LayoutSettings(Number(SettingsCatalog.FolderWidth), Number(SettingsCatalog.ListWidth), Number(SettingsCatalog.ListHeight)),
                JsonSerializer.Deserialize(Value(SettingsCatalog.QuickSteps), CowlookJsonContext.Default.QuickStepArray)!,
                new ActionSettings(Words(SettingsCatalog.RowActions), Words(SettingsCatalog.BarActions), Words(SettingsCatalog.MessageActions),
                    Value(SettingsCatalog.SwipeLeft), Value(SettingsCatalog.SwipeRight))),
            new CalendarSettings(
                Value(SettingsCatalog.FirstDayOfWeek),
                Words(SettingsCatalog.WorkDays),
                new WorkingHours(Value(SettingsCatalog.WorkStart), Value(SettingsCatalog.WorkEnd)),
                int.Parse(Value(SettingsCatalog.TimeScale), CultureInfo.InvariantCulture),
                int.Parse(Value(SettingsCatalog.DefaultReminder), CultureInfo.InvariantCulture),
                bool.Parse(Value(SettingsCatalog.ShowDeclined)),
                bool.Parse(Value(SettingsCatalog.ShowWeekNumbers)),
                Value(SettingsCatalog.MeetingUrl),
                JsonSerializer.Deserialize(Value(SettingsCatalog.HoursByDay), CowlookJsonContext.Default.DayHoursArray)!,
                Value(SettingsCatalog.SecondTimeZone),
                Number(SettingsCatalog.DefaultDuration),
                Value(SettingsCatalog.Shorten),
                Number(SettingsCatalog.ShortenShort),
                Number(SettingsCatalog.ShortenLong),
                bool.Parse(Value(SettingsCatalog.DeletesInvitations))),
            new ViewState(new CalendarViewState(
                Value(SettingsCatalog.CalendarView), int.Parse(Value(SettingsCatalog.CalendarDayCount), CultureInfo.InvariantCulture),
                bool.Parse(Value(SettingsCatalog.WebCalendarNoticeSeen)), bool.Parse(Value(SettingsCatalog.CalendarIsSplit))),
                new MailViewState(bool.Parse(Value(SettingsCatalog.ShowsAgenda)), Ids(SettingsCatalog.MoveTargets),
                    JsonSerializer.Deserialize(Value(SettingsCatalog.FolderOrders), CowlookJsonContext.Default.FolderSortArray)!))),
            [.. settings.ExplicitValues.Keys.Order(StringComparer.Ordinal)]);

        Guid[] Ids(string key) => [.. Value(key).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse)];

        string[] Words(string key) => Value(key).Split(',', StringSplitOptions.RemoveEmptyEntries);

        int Number(string key) => int.Parse(Value(key), CultureInfo.InvariantCulture);

        string Value(string key) => SettingsCatalog.Effective(settings.ExplicitValues, key);
    }
}
