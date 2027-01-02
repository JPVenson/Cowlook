using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Persistence;

/// <summary>The only way into this assembly. Everything behind the repository interfaces is internal.</summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Registers the store. One request is one scope: one context, one connection, one principal.</summary>
    public static IServiceCollection AddCowlookPersistence(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CowlookDbContext>(options => options.UseNpgsql(connectionString)
            // Lists of short texts are kept as one value on purpose. Nobody can do anything about it when the server starts.
            .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.AccidentalScalarCollection)));
        services.AddScoped<DataScope>();
        services.AddSingleton<ISingleInstanceLock>(_ => new SingleInstanceLock(connectionString));
        services.AddScoped<IDatabaseStartup, DatabaseStartup>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IChangeScopeRepository, ChangeScopeRepository>();
        services.AddScoped<IPrincipalRepository, PrincipalRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IFolderRepository, FolderRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();
        services.AddScoped<IGroupwareAccountRepository, GroupwareAccountRepository>();
        services.AddScoped<ICalendarRepository, CalendarRepository>();
        services.AddScoped<ICalendarSourceRepository, CalendarSourceRepository>();
        services.AddScoped<ICalendarItemRepository, CalendarItemRepository>();
        services.AddScoped<IReminderStateRepository, ReminderStateRepository>();
        services.AddScoped<IContactRepository, ContactRepository>();
        services.AddScoped<ITrustedSenderRepository, TrustedSenderRepository>();
        services.AddScoped<IKeyRepository, KeyRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ICalendarPublicationRepository, CalendarPublicationRepository>();
        services.AddScoped<ISnoozeRepository, SnoozeRepository>();
        services.AddScoped<ICleanUpRepository, CleanUpRepository>();
        services.AddScoped<IDmarcRepository, DmarcRepository>();
        services.AddScoped<IDraftRepository, DraftRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IIdentityRepository, IdentityRepository>();
        services.AddScoped<ISignaturePictureRepository, SignaturePictureRepository>();
        services.AddScoped<IPeopleRepository, PeopleRepository>();
        services.AddScoped<IRuleVersionRepository, RuleVersionRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IPushTargetRepository, PushTargetRepository>();
        services.AddScoped<IPendingAuthorizationRepository, PendingAuthorizationRepository>();
        services.AddScoped<IAppPasswordRepository, AppPasswordRepository>();
        services.AddScoped<IAccountCredentialRepository, AccountCredentialRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IRetentionRepository, RetentionRepository>();
        services.AddScoped<IOperatorRepository, OperatorRepository>();
        return services;
    }
}
