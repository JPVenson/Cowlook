using Cowlook.Contracts;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class BootstrapService(
    IPrincipalRepository principals, IAccountService accounts, IFolderService folders, ISettingsService settings, TimeProvider clock)
    : IBootstrapService
{
    private const int RevalidateSeconds = 300;

    private static readonly SessionFeatures Features = new(DesktopNotifications: false, ExternalSenderTag: false,
        InlinePreviews: false, QuoteEditing: false, RemoteContent: false, SenderAllowList: false);

    public async Task<SessionResponse> GetSessionAsync(SessionDto session, CancellationToken cancellationToken)
    {
        var principal = await principals.GetAsync(session.Scope, cancellationToken);
        return new(session.Id.Value, new(principal.Id.Value, principal.Subject, principal.DisplayName), session.Authenticator,
            session.CreatedAt, session.AbsoluteExpiresAt, RevalidateSeconds, new(BuildInfo.Id, clock.GetUtcNow()), Features,
            new SessionLimits(), new UiInfo(Cultures: ["en", "de"]));
    }

    public async Task<BootstrapResponse> GetAsync(SessionDto session, CancellationToken cancellationToken)
    {
        // One after the other: all repositories of a request share one database connection.
        var document = await settings.GetAsync(session.Scope, cancellationToken);
        return new(
            await GetSessionAsync(session, cancellationToken),
            await accounts.ListAsync(session.Scope, cancellationToken),
            await folders.ListAsync(session.Scope, [], cancellationToken),
            document,
            // The state vector arrives with the event stream (WP-110). Until then only settings can change elsewhere.
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["account"] = "0", ["folder"] = "0", ["message"] = "0", ["settings"] = document.Etag
            },
            FirstWindow: null,
            SyncState: "stopped");
    }
}
