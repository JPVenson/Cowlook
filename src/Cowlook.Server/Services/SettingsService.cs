using System.Globalization;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Settings;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class SettingsService(
    ISettingsRepository settings, IChangeScopeRepository changes, IUnitOfWork unitOfWork, ChangePublisher publisher, TimeProvider clock) : ISettingsService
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

    private static SettingsDocument ToDocument(SettingsDto settings)
    {
        return new(SchemaVersion, EtagOf(settings), new ViewSettings(
            new AppearanceSettings(Value(SettingsCatalog.Theme)),
            new GeneralSettings(Value(SettingsCatalog.Language), bool.Parse(Value(SettingsCatalog.DesktopNotifications))),
            new MailSettings(
                new ListSettings(
                    Value(SettingsCatalog.Density),
                    Value(SettingsCatalog.LeadingElement),
                    int.Parse(Value(SettingsCatalog.PreviewLines), CultureInfo.InvariantCulture),
                    bool.Parse(Value(SettingsCatalog.SenderFirst)),
                    Value(SettingsCatalog.RowLayout),
                    bool.Parse(Value(SettingsCatalog.Conversations))),
                new ReadingPaneSettings(Value(SettingsCatalog.ReadingPanePosition)),
                new ComposeSettings(
                    int.Parse(Value(SettingsCatalog.UndoSeconds), CultureInfo.InvariantCulture),
                    bool.Parse(Value(SettingsCatalog.AlwaysShowBcc)),
                    bool.Parse(Value(SettingsCatalog.RemindOfAttachments))),
                new FolderSettings(Ids(SettingsCatalog.FavouriteFolders), Ids(SettingsCatalog.CollapsedFolders)))),
            [.. settings.ExplicitValues.Keys.Order(StringComparer.Ordinal)]);

        Guid[] Ids(string key) => [.. Value(key).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse)];

        string Value(string key) => SettingsCatalog.Effective(settings.ExplicitValues, key);
    }
}
