using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;

namespace Cowlook.Server.Services;

internal sealed class BootstrapService(
    IPrincipalRepository principals, IAccountService accounts, IFolderService folders, ISettingsService settings,
    IStateService states, HostingOptions hosting, UiOptions ui, BrandAssets look, TimeProvider clock)
    : IBootstrapService
{
    private const int RevalidateSeconds = 300;

    private static readonly SessionFeatures Features = new(ExternalSenderTag: false, InlinePreviews: false);

    public async Task<SessionResponse> GetSessionAsync(SessionDto session, CancellationToken cancellationToken)
    {
        var principal = await principals.GetAsync(session.Scope, cancellationToken);
        return new(session.Id.Value, new(principal.Id.Value, principal.Subject, principal.DisplayName), session.Authenticator,
            session.CreatedAt, session.AbsoluteExpiresAt, RevalidateSeconds, new(BuildInfo.Id, clock.GetUtcNow()), Features,
            new SessionLimits(MaxAttachmentsPerDraft: DraftLimits.MaxAttachments, MaxUploadBytes: hosting.MaxUploadSize), new UiInfo(ui.ProductName, ui.Brand?.Color, look.LogoUrl, ui.HelpUrl?.AbsoluteUri, ui.SupportUrl?.AbsoluteUri,
                Cultures: [ui.DefaultCulture, .. UiOptions.ShippedCultures.Where(culture => culture != ui.DefaultCulture)], MeetingUrl: ui.MeetingUrl?.OriginalString, DarkLogoUrl: look.DarkLogoUrl, IsBrandLight: ui.Brand?.IsLight ?? false));
    }

    public async Task<BootstrapResponse> GetAsync(SessionDto session, CancellationToken cancellationToken)
    {
        // The states come first, so they cannot promise a change that the data read after them does not show.
        // One after the other: all repositories of a request share one database connection.
        var vector = await states.GetAsync(session.Scope, cancellationToken);
        return new(
            await GetSessionAsync(session, cancellationToken),
            await accounts.ListAsync(session.Scope, cancellationToken),
            await folders.ListAsync(session.Scope, [], cancellationToken),
            await settings.GetAsync(session.Scope, cancellationToken),
            vector);
    }
}
