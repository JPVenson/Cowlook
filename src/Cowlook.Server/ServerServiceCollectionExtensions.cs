using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Credentials;
using Cowlook.Persistence;
using Cowlook.Core.Broker;
using Cowlook.Core.Repositories;
using Cowlook.Cryptography;
using Cowlook.Providers.Dav;
using Cowlook.Providers.Graph;
using Cowlook.Providers.Imap;
using Cowlook.Providers.Mailcow;
using Cowlook.Providers.Sieve;
using Cowlook.Rendering;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Logging;
using Cowlook.Server.Management;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Development;
using Cowlook.Server.Services.Exports;
using Cowlook.Server.Services.Dmarc;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Keys;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Rules;
using Cowlook.Server.Services.Sogo;
using Cowlook.Server.Services.Notices;
using Cowlook.Server.Services.Sync;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server;

/// <summary>The composition root: one method per layer.</summary>
internal static class ServerServiceCollectionExtensions
{
    public static IServiceCollection AddCowlookServices(this IServiceCollection services, CowlookOptions options, bool isDevelopment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.AddSingleton(options.Hosting);
        services.AddScoped<PublicAddress>();
        services.AddSingleton(options.Session);
        services.AddSingleton(options.Ui);
        services.AddSingleton<BrandAssets>();
        services.AddSingleton(options.Security);
        services.Configure<ForwardedHeadersOptions>(headers =>
        {
            headers.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            headers.ForwardLimit = 1;
            headers.AllowedHosts = [.. options.Hosting.Urls.Select(url => url.Host)];
            headers.KnownProxies.Clear();
            headers.KnownIPNetworks.Clear();
            foreach (var network in options.Hosting.TrustedProxies)
            {
                headers.KnownIPNetworks.Add(network);
            }
        });
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IPrincipalService, PrincipalService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IFolderService, FolderService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IStateService, StateService>();
        services.AddScoped<IBootstrapService, BootstrapService>();
        services.AddSingleton<AppPasswordProtector>();
        services.AddSingleton<AccountPasswordProtector>();
        services.AddSingleton<AuthorizationProtector>();
        services.AddSingleton<AccountTokens>();
        services.AddScoped<OwnMailbox>();
        services.AddScoped<IQuarantineService, QuarantineService>();
        services.AddScoped<ITemporaryAddressService, TemporaryAddressService>();
        services.AddScoped<IProtectionService, ProtectionService>();
        services.AddScoped<IRoomService, RoomService>();
        services.AddScoped<IMailFetchService, MailFetchService>();
        services.AddScoped<IAccountAuthorizationService, AccountAuthorizationService>();
        services.AddScoped<IBackEndCredentialProvider, AccountCredentialProvider>();
        services.AddScoped<IAccessService, AccessService>();
        services.AddSingleton(options.Retention);
        services.AddSingleton(options.Storage);
        services.AddSingleton(options.Content);
        services.AddHostedService<LogLevelWatcher>();
        services.AddHostedService<SessionSweeper>();
        services.AddSingleton<ClientErrorLog>();
        services.AddSingleton<ContentPolicyLog>();
        services.AddSingleton<IDiskSpace, DiskSpace>();
        services.AddSingleton<StorageGuard>();
        services.AddHostedService(provider => provider.GetRequiredService<StorageGuard>());
        services.AddSingleton<SystemScopeRunner>();
        services.AddHostedService<SingleInstanceGuard>();

        // Shorter than the time a container gets to stop, so that everything ends in order.
        services.Configure<HostOptions>(host => host.ShutdownTimeout = TimeSpan.FromSeconds(20));
        if (!isDevelopment)
        {
            // Every address is built from a configured one, so nobody has a reason to ask for another (architecture/12, section 4.2).
            services.Configure<HostFilteringOptions>(filter => (filter.AllowedHosts, filter.IncludeFailureMessage) = ([.. options.Hosting.Urls.Select(url => url.Host)], false));
        }

        return services;
    }

    /// <summary>The mail server, the engine that works with it, and the way people prove whose mailbox it is.</summary>
    public static IServiceCollection AddMail(this IServiceCollection services, CowlookOptions options, MailServers servers)
    {
        var backEnd = servers.Own;
        services.AddSingleton(servers);
        services.AddSingleton(backEnd);
        services.AddImapProvider(servers);
        services.AddMicrosoftAccounts(servers, options.Hosting, SecretReader.TryRead);
        services.AddSingleton(options.Diagnostics);
        services.AddSingleton<ProtocolTrace>();
        services.AddSingleton<IProtocolTrace>(provider => provider.GetRequiredService<ProtocolTrace>());
        services.AddHostedService(provider => provider.GetRequiredService<ProtocolTrace>());
        services.AddSingleton<ChangeHub>();
        services.AddScoped<ChangePublisher>();
        services.AddSingleton(provider => new ConnectionBudget(backEnd.Imap.MaxConnections, provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<MailboxEngine>();
        services.AddSingleton<AccountCleaner>();
        services.AddSingleton<BackupInspector>();
        services.AddSingleton(options.Updates);
        services.AddSingleton<ImageRegistry>();
        services.AddSingleton<VersionCheck>();
        services.AddHostedService(provider => provider.GetRequiredService<VersionCheck>());
        services.AddSingleton<StatusReader>();
        services.AddSingleton<OperatorService>();
        services.AddHostedService<ManagementListener>();
        services.AddSingleton<StatusMonitor>();
        services.AddHostedService(provider => provider.GetRequiredService<StatusMonitor>());
        services.AddSingleton<FileSweeper>();
        services.AddSingleton<RetentionJob>();
        services.AddHostedService(provider => provider.GetRequiredService<RetentionJob>());
        services.AddSingleton<IMailboxEngine>(provider => provider.GetRequiredService<MailboxEngine>());
        services.AddHostedService(provider => provider.GetRequiredService<MailboxEngine>());
        services.AddScoped<IMessageListService, MessageListService>();
        services.AddScoped<IMessageActionService, MessageActionService>();
        services.AddScoped<MessageTransfer>();
        services.AddScoped<IFolderCommandService, FolderCommandService>();
        services.AddScoped<IFolderOrderService, FolderOrderService>();
        services.AddScoped<IFolderSharingService, FolderSharingService>();
        services.AddScoped<IMessageContentService, MessageContentService>();
        services.AddSingleton<ExportTurns>();
        services.AddScoped<IFolderExportService, FolderExportService>();
        services.AddScoped<IMessageImportService, MessageImportService>();
        services.AddScoped<ITrustedSenderService, TrustedSenderService>();
        services.AddCowlookSieve(servers);
        services.AddSingleton<AccountFilters>();
        services.AddScoped<FilterContextReader>();
        services.AddSingleton<ReplyTexts>();
        services.AddScoped<IMailboxFilterService, MailboxFilterService>();
        services.AddScoped<SogoSignatures>();
        services.AddScoped<SogoFolders>();
        services.AddScoped<ISogoImportService, SogoImportService>();
        services.AddScoped<IRuleMatchService, RuleMatchService>();
        services.AddSingleton<FilterWatcher>();
        services.AddHostedService(provider => provider.GetRequiredService<FilterWatcher>());
        services.AddSingleton<MessageCache>();
        services.AddHostedService(provider => provider.GetRequiredService<MessageCache>());
        services.AddCowlookRendering();
        services.AddCowlookCryptography();
        services.AddSingleton<UnlockedKeys>();
        services.AddScoped<CurrentSession>();
        services.AddScoped<IKeyService, KeyService>();
        services.AddScoped<IPublishedKeys, PublishedKeys>();
        services.AddScoped<MessageOpener>();
        services.AddScoped<MessageSealer>();
        ProtectDrafts(services);
        services.AddScoped<IKeyFinder, KeyFinder>();
        services.AddSingleton<MessageKeys>();
        services.AddScoped<BodySearch>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddSingleton<SnoozeWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<SnoozeWorker>());
        services.AddScoped<ICleanUpService, CleanUpService>();
        services.AddSingleton<CleanUpWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<CleanUpWorker>());
        services.AddScoped<IDmarcService, DmarcService>();
        services.AddSingleton<DmarcWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<DmarcWorker>());
        services.AddSingleton<IDnsTexts, DnsTexts>();
        services.AddSingleton<DmarcRecordCheck>();
        services.AddSingleton<HostNames>();
        services.AddScoped<ISenderService, SenderService>();
        services.AddScoped<SignaturePictures>();
        services.AddScoped<IDraftService, DraftService>();
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddScoped<IReceiptService, ReceiptService>();
        services.AddScoped<ReceiptFinder>();
        services.AddScoped<IPeopleService, PeopleService>();
        services.AddScoped<MessageBuilder>();
        services.AddScoped<SendJob>();
        services.AddSingleton<ComposeFiles>();
        services.AddSingleton<RefusedCredentials>();
        services.AddSingleton<DraftCopier>();
        services.AddSingleton<SentCopies>();
        services.AddSingleton<SenderEnforcement>();
        services.AddSingleton<MessageLimit>();
        services.AddSingleton<OutboxWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxWorker>());
        services.AddSingleton<RenderPool>();
        services.AddSingleton<RemoteImageAddress>();
        services.AddSingleton<LeaveAddress>();
        services.AddSingleton(new RemoteImageClient(OwnHosts(options, backEnd), options.Content.AdditionalDeniedNetworks));
        services.AddSingleton(new KeyDirectoryClient(OwnHosts(options, backEnd), options.Content.AdditionalDeniedNetworks));
        services.AddScoped<IRemoteImageService, RemoteImageService>();
        services.AddScoped<IEventStreamService, EventStreamService>();
        services.AddSingleton(options.Notifications);
        services.AddSingleton(options.KeyRing);
        services.AddSingleton<PushKey>();
        services.AddSingleton(provider => new PushClient(provider.GetRequiredService<PushKey>(), options.Content.AdditionalDeniedNetworks));
        services.AddScoped<NoticeSender>();
        services.AddScoped<INoticeService, NoticeService>();
        services.AddSingleton<NoticeWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<NoticeWorker>());
        services.AddMemoryCache();

        services.AddScoped<IAccountLinkService, AccountLinkService>();
        services.AddScoped<IMailboxSignInService, MailboxSignInService>();
        services.AddSingleton<GrantSynchronizer>();
        services.AddHostedService(provider => provider.GetRequiredService<GrantSynchronizer>());
        if (backEnd.IsMailcow)
        {
            services.AddBrokerClient(options.Broker, SecretReader.Read(options.Broker.TokenFile));
            services.AddScoped<IMailcowSignInService, MailcowSignInService>();
        }
        else
        {
            services.AddSingleton<IBroker, DevelopmentBroker>();
            services.AddScoped<IDevelopmentSignInService, DevelopmentSignInService>();
            services.AddScoped<SignInFormFilter>();
        }

        return services;
    }

    /// <summary>Calendars, tasks, contacts and reminders, and the engine that keeps them up to date.</summary>
    public static IServiceCollection AddGroupware(this IServiceCollection services, CowlookOptions cowlook, MailServers servers)
    {
        services.AddCowlookDav([.. servers.Linkable.Prepend(servers.Own).Where(server => server.Dav is not null).Select(server => KeyValuePair.Create(server.Id, ToDavOptions(server, server.Dav!)))]);
        services.AddMicrosoftGraph(servers);
        services.AddSingleton(new OutboundGuard(OwnHosts(cowlook, servers.Own), cowlook.Content.AdditionalDeniedNetworks, allowedNetworks: cowlook.Content.AllowedCalendarNetworks));
        services.AddExternalCalendars(provider => provider.GetRequiredService<OutboundGuard>().ConnectAsync);
        services.AddSingleton<CalendarFeedClient>();
        services.AddSingleton<CalendarSourceProtector>();
        services.AddSingleton<CalendarSourceOpener>();
        services.AddSingleton<ObjectIndexer>();
        services.AddSingleton<ContactIndexer>();
        services.AddSingleton<GroupwareEngine>();
        services.AddSingleton<IGroupwareEngine>(provider => provider.GetRequiredService<GroupwareEngine>());
        services.AddSingleton<IPresenceFollower>(provider => provider.GetRequiredService<GroupwareEngine>());
        services.AddHostedService(provider => provider.GetRequiredService<GroupwareEngine>());
        services.AddScoped<GroupwareStore>();
        services.AddSingleton<CalendarObjectWriter>();
        services.AddSingleton<SplitRepair>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<ICalendarSourceService, CalendarSourceService>();
        services.AddScoped<ICalendarSharingService, CalendarSharingService>();
        services.AddSingleton(cowlook.Publishing);
        services.AddSingleton<PublicationProtector>();
        services.AddScoped<ICalendarPublishingService, CalendarPublishingService>();
        services.AddScoped<IAddressBookSharingService, AddressBookSharingService>();
        services.AddScoped<ICalendarImportService, CalendarImportService>();
        services.AddScoped<EventService>();
        services.AddScoped<IEventService>(provider => provider.GetRequiredService<EventService>());
        services.AddScoped<IInvitationService, InvitationService>();
        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<IReminderService, ReminderService>();
        services.AddScoped<IContactService, ContactService>();
        services.AddScoped<ContactWriter>();
        services.AddScoped<CalendarTransfer>();
        services.AddScoped<IContactImportService, ContactImportService>();
        services.AddScoped<IExportService, ExportService>();
        services.AddScoped<IContactSuggestions, ContactSuggestions>();
        return services;
    }

    private static DavOptions ToDavOptions(BackEndOptions server, DavEndpointOptions dav)
    {
        var options = new DavOptions { BaseUrl = dav.BaseUrl, Dialect = dav.IsSogo ? DavDialect.Sogo : DavDialect.Generic, MaxConcurrentRequests = dav.MaxConcurrentRequests, Endpoint = dav.Endpoint };
        if (server.TrustAnchorFile is not { } file)
        {
            return options;
        }

        var roots = new X509Certificate2Collection();
        roots.ImportFromPemFile(file);
        return options with { TrustedRoots = roots };
    }

    /// <summary>Puts a layer over the store that keeps the text of messages unreadable that will be encrypted.</summary>
    private static void ProtectDrafts(IServiceCollection services)
    {
        var inner = services.Single(service => service.ServiceType == typeof(IDraftRepository));
        services.Remove(inner);
        services.AddScoped<IDraftRepository>(provider => new SecretDraftRepository(
            (IDraftRepository)ActivatorUtilities.CreateInstance(provider, inner.ImplementationType!), provider.GetRequiredService<IDataProtectionProvider>()));
    }

    /// <summary>
    /// Hosts that have clients of their own here. Nobody else sends this server there. The calendars of other servers are not among them:
    /// somebody can have a calendar there without adding a mailbox.
    /// </summary>
    private static string[] OwnHosts(CowlookOptions options, BackEndOptions backEnd) =>
    [
        .. options.Hosting.Urls.Select(url => url.Host), backEnd.Hostname, backEnd.WebUrl.Host, backEnd.Dav!.BaseUrl.Host, options.Broker.Address.Host,
        .. options.LinkableServers.Prepend(backEnd).SelectMany(server => new[] { server.Web, server.Dav?.Endpoint, server.Imap.Endpoint, server.Smtp, server.Filters.Endpoint }).OfType<EndpointOptions>().Select(endpoint => endpoint.Host)
    ];

    public static IServiceCollection AddCowlookApi(this IServiceCollection services, bool hasMailcow)
    {
        services.AddControllers(options =>
        {
            // Each kind of mail server has its own way to sign in, and the other one does not exist.
            options.Conventions.Add(hasMailcow ? new WithoutDevelopmentControllers() : new WithoutMailcowSignIn());
        }).AddJsonOptions(options =>
        {
            ConfigureJson(options.JsonSerializerOptions);

            // A misspelt member of a request is an error of the caller, not something to ignore.
            options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        });

        // The OpenAPI generator reads these options and not those of MVC.
        services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
        services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = ApiProblems.FromModelState);
        services.AddRateLimiter(RateLimits.Configure);
        services.AddOpenApi(ApiDescription.DocumentName, ApiDescription.Configure);
        return services;
    }

    private static void ConfigureJson(JsonSerializerOptions options)
    {
        options.TypeInfoResolverChain.Insert(0, CowlookJsonContext.Default);
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.NumberHandling = JsonNumberHandling.Strict;
    }
}
