using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Persistence.Repositories;
using System.Globalization;

namespace Cowlook.Server.Services;

public interface ISettingsApplicationService
{
    SettingsDocument ReadSettings(PrincipalScope scope);
    (bool Matched, SettingsDocument Current) Update(PrincipalScope scope, SettingsPatch patch, IReadOnlyCollection<string>? ifMatch);
}

public sealed class SettingsApplicationService(ICowlookRepository repository) : ISettingsApplicationService
{
    public SettingsDocument ReadSettings(PrincipalScope scope) => ToDocument(repository.GetSettings(scope));

    public (bool Matched, SettingsDocument Current) Update(PrincipalScope scope, SettingsPatch patch,
        IReadOnlyCollection<string>? ifMatch)
    {
        var result = repository.UpdateSettings(scope, patch, ifMatch);
        return (result.Matched, ToDocument(result.Current));
    }

    internal static SettingsDocument ToDocument(SettingsDto row)
    {
        var values = row.ExplicitValues;
        return new(1, row.Etag, new ViewSettings(
            new(SettingsPatch.Effective(values, "appearance.theme")),
            new(SettingsPatch.Effective(values, "general.language")),
            new(
                new(
                    SettingsPatch.Effective(values, "mail.list.density"),
                    SettingsPatch.Effective(values, "mail.list.leadingElement"),
                    int.Parse(SettingsPatch.Effective(values, "mail.list.previewLines"), CultureInfo.InvariantCulture),
                    bool.Parse(SettingsPatch.Effective(values, "mail.list.senderFirst")),
                    SettingsPatch.Effective(values, "mail.list.rowLayout")),
                new(SettingsPatch.Effective(values, "mail.readingPane.position")))),
            values.Keys.Order(StringComparer.Ordinal).ToArray());
    }
}
