using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Development;
using Cowlook.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Persistence;

/// <summary>The only way into this assembly. Everything behind the repository interfaces is internal.</summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Registers the store. One request is one scope: one context, one connection, one principal.</summary>
    public static IServiceCollection AddCowlookPersistence(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CowlookDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<DataScope>();
        services.AddSingleton<ISingleInstanceLock>(_ => new SingleInstanceLock(connectionString));
        services.AddScoped<IDatabaseStartup, DatabaseStartup>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IChangeScopeRepository, ChangeScopeRepository>();
        services.AddScoped<IPrincipalRepository, PrincipalRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IFolderRepository, FolderRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IPendingAuthorizationRepository, PendingAuthorizationRepository>();
        services.AddScoped<IAppPasswordRepository, AppPasswordRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        return services;
    }

    /// <summary>Registers the fictional mailbox. For the development environment only.</summary>
    public static IServiceCollection AddDevelopmentMailbox(this IServiceCollection services) =>
        services.AddSingleton<IDevelopmentMailboxRepository, DevelopmentMailboxRepository>();
}
