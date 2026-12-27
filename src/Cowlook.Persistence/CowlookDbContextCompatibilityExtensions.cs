using System.Runtime.CompilerServices;
using Cowlook.Core;
using Cowlook.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cowlook.Persistence;

/// Compatibility helpers for the standalone development harness. Application code should inject
/// <see cref="ICowlookRepository"/> directly. The DbContext itself remains a DbSet-only unit of work.
public static class CowlookDbContextCompatibilityExtensions
{
    public static Guid EnsureDevelopmentPrincipal(this CowlookDbContext context, string name = "development") =>
        Repository(context).EnsureDevelopmentPrincipal(name);

    public static PrincipalDto GetPrincipal(this CowlookDbContext context, PrincipalScope scope) =>
        Repository(context).GetPrincipal(scope);

    public static IReadOnlyList<AccountDto> GetAccounts(this CowlookDbContext context, PrincipalScope scope) =>
        Repository(context).GetAccounts(scope);

    public static IReadOnlyList<FolderDto> GetFolders(this CowlookDbContext context, PrincipalScope scope) =>
        Repository(context).GetFolders(scope);

    public static SettingsDto GetSettings(this CowlookDbContext context, PrincipalScope scope) =>
        Repository(context).GetSettings(scope);

    public static (bool Matched, SettingsDto Current) UpdateSettings(this CowlookDbContext context,
        PrincipalScope scope, SettingsPatch patch, IReadOnlyCollection<string>? ifMatch = null) =>
        Repository(context).UpdateSettings(scope, patch, ifMatch);

    public static void RefreshDemoFolders(this CowlookDbContext context, PrincipalScope scope) =>
        Repository(context).RefreshDemoFolders(scope);

    public static bool CanAccessAccount(this CowlookDbContext context, PrincipalScope scope, Guid accountId) =>
        Repository(context).CanAccessAccount(scope, accountId);

    public static AccountScope RequireAccount(this CowlookDbContext context, PrincipalScope scope, Guid accountId) =>
        Repository(context).RequireAccount(scope, accountId);

    public static SessionDto? FindSession(this CowlookDbContext context, string secret) =>
        Repository(context).FindSession(secret);

    public static SessionCreationDto CreateSession(this CowlookDbContext context, Guid principalId,
        bool sharedComputer = false) => Repository(context).CreateSession(principalId, sharedComputer);

    public static void EndSession(this CowlookDbContext context, SessionDto session) =>
        Repository(context).EndSession(session);

    public static void EndSessionsForPrincipal(this CowlookDbContext context, PrincipalScope scope) =>
        Repository(context).EndSessionsForPrincipal(scope);

    internal static void RegisterRuntime(CowlookDbContext context, TimeProvider clock,
        IConfiguration? configuration, DemoMailbox? mailbox) => Runtime.Register(context, clock, configuration, mailbox);

    private static CowlookRepository Repository(CowlookDbContext context)
    {
        var runtime = Runtime.TryGet(context);
        return new CowlookRepository(context, runtime?.Clock ?? TimeProvider.System,
            runtime?.Configuration, runtime?.Mailbox);
    }

    private sealed record RuntimeOptions(TimeProvider Clock, IConfiguration? Configuration, DemoMailbox? Mailbox);

    private static class Runtime
    {
        private static readonly ConditionalWeakTable<CowlookDbContext, RuntimeOptions> Values = new();

        public static void Register(CowlookDbContext context, TimeProvider clock,
            IConfiguration? configuration, DemoMailbox? mailbox)
        {
            Values.Remove(context);
            Values.Add(context, new RuntimeOptions(clock, configuration, mailbox));
        }

        public static RuntimeOptions? TryGet(CowlookDbContext context) =>
            Values.TryGetValue(context, out var value) ? value : null;
    }

    internal static DbContextOptions<CowlookDbContext> CreateOptions(
        DbContextOptions<CowlookDbContext>? options)
    {
        if (options is not null) return options;
        return new DbContextOptionsBuilder<CowlookDbContext>()
            .UseInMemoryDatabase($"cowlook-{Guid.CreateVersion7():N}")
            .Options;
    }
}
