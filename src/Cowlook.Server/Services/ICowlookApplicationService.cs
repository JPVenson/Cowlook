using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Persistence.Repositories;

namespace Cowlook.Server.Services;

public interface ICowlookApplicationService
{
    SessionResponse GetSession(PrincipalScope scope, SessionDto session);
    BootstrapResponse GetBootstrap(PrincipalScope scope, SessionDto session);
    IReadOnlyList<AccountSummary> GetAccounts(PrincipalScope scope);
    IReadOnlyList<FolderSummary> GetFolders(PrincipalScope scope, IEnumerable<Guid> accountIds);
    void EndSession(SessionDto session);
    void EndAllSessions(PrincipalScope scope);
}

public sealed class CowlookApplicationService(
    ICowlookRepository repository,
    TimeProvider clock) : ICowlookApplicationService
{
    private static readonly string BuildId = typeof(CowlookApplicationService).Assembly.GetName().Version?.ToString() ?? "dev";

    public SessionResponse GetSession(PrincipalScope scope, SessionDto session)
    {
        var principal = repository.GetPrincipal(scope);
        return new(session.Id, new(principal.Id, principal.Name, principal.DisplayName), "development",
            session.CreatedAt, session.AbsoluteExpiresAt, 300, new(BuildId, clock.GetUtcNow()),
            new(DesktopNotifications: false, ExternalSenderTag: false, InlinePreviews: false,
                QuoteEditing: false, RemoteContent: false, SenderAllowList: false),
            new(), new(Cultures: ["en", "de"]));
    }

    public BootstrapResponse GetBootstrap(PrincipalScope scope, SessionDto session)
    {
        var settings = SettingsApplicationService.ToDocument(repository.GetSettings(scope));
        return new(GetSession(scope, session), repository.GetAccounts(scope).Select(ToAccount).ToArray(),
            repository.GetFolders(scope).Select(ToFolder).ToArray(), settings,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["account"] = "0", ["folder"] = "0", ["message"] = "0", ["settings"] = settings.Etag
            }, null, "stopped");
    }

    public IReadOnlyList<AccountSummary> GetAccounts(PrincipalScope scope) =>
        repository.GetAccounts(scope).Select(ToAccount).ToArray();

    public IReadOnlyList<FolderSummary> GetFolders(PrincipalScope scope, IEnumerable<Guid> accountIds)
    {
        var requested = accountIds.ToHashSet();
        if (requested.Any(id => !repository.CanAccessAccount(scope, id)))
            throw new KeyNotFoundException("Unknown account.");
        return repository.GetFolders(scope)
            .Where(row => requested.Count == 0 || requested.Contains(row.AccountId))
            .Select(ToFolder).ToArray();
    }

    public void EndSession(SessionDto session) => repository.EndSession(session);
    public void EndAllSessions(PrincipalScope scope) => repository.EndSessionsForPrincipal(scope);

    private static AccountSummary ToAccount(AccountDto row) =>
        new(row.Id, row.BackendId, row.BackendType, row.Address, row.DisplayName, true, "signIn",
            new(FreeFormFrom: false, WildcardIdentities: false, UserDefinedIdentities: false, SenderProbe: false,
                BodySearch: false, RawMessage: false, Archive: false, ReportJunk: false), new(), new("stopped"));

    private static FolderSummary ToFolder(FolderDto row) =>
        new(row.Id, row.AccountId, row.Name, row.ParentId, row.Role, row.Total, row.Unread, row.IsSelectable);
}
