using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped(services => new HttpClient(new ReadRetryHandler(services.GetRequiredService<TimeProvider>()) { InnerHandler = new HttpClientHandler() })
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
});

// Infrastructure: typed calls to the API.
builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped<ISessionRepository, HttpSessionRepository>();
builder.Services.AddScoped<IAccountRepository, HttpAccountRepository>();
builder.Services.AddScoped<IQuarantineRepository, HttpQuarantineRepository>();
builder.Services.AddScoped<ICleanUpRepository, HttpCleanUpRepository>();
builder.Services.AddScoped<IDmarcRepository, HttpDmarcRepository>();
builder.Services.AddScoped<ITemporaryAddressRepository, HttpTemporaryAddressRepository>();
builder.Services.AddScoped<IProtectionRepository, HttpProtectionRepository>();
builder.Services.AddScoped<IMailFetchRepository, HttpMailFetchRepository>();
builder.Services.AddScoped<IMailRepository, HttpMailRepository>();
builder.Services.AddScoped<IEventRepository, HttpEventRepository>();
builder.Services.AddScoped<IComposeRepository, HttpComposeRepository>();
builder.Services.AddScoped<ISenderRepository, HttpSenderRepository>();
builder.Services.AddScoped<IKeyRepository, HttpKeyRepository>();
builder.Services.AddScoped<ISettingsRepository, HttpSettingsRepository>();
builder.Services.AddScoped<IFilterRepository, HttpFilterRepository>();
builder.Services.AddScoped<ISogoImportRepository, HttpSogoImportRepository>();
builder.Services.AddScoped<ICalendarRepository, HttpCalendarRepository>();
builder.Services.AddScoped<IInvitationRepository, HttpInvitationRepository>();
builder.Services.AddScoped<IReminderRepository, HttpReminderRepository>();
builder.Services.AddScoped<ITaskRepository, HttpTaskRepository>();
builder.Services.AddScoped<IContactRepository, HttpContactRepository>();
builder.Services.AddScoped<ISharingRepository, HttpSharingRepository>();

// Application: state and use cases. Components know only these interfaces.
builder.Services.AddScoped<INavigator, BrowserNavigator>();
builder.Services.AddScoped<ClientSession>();
builder.Services.AddScoped<IMailService, MailService>();
builder.Services.AddScoped<IReadingService, ReadingService>();
builder.Services.AddScoped<ISelectionService, SelectionService>();
builder.Services.AddScoped<ISearchHistory, SearchHistory>();
builder.Services.AddScoped<ISenderService, SenderService>();
builder.Services.AddScoped<IKeyService, KeyService>();
builder.Services.AddScoped<IOutboxService, OutboxService>();
builder.Services.AddScoped<IComposeService, ComposeService>();
builder.Services.AddScoped<IFilterService, FilterService>();
builder.Services.AddScoped<IRuleRunService, RuleRunService>();
builder.Services.AddScoped<ISogoImportService, SogoImportService>();
builder.Services.AddScoped<IFilingService, FilingService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IPhotoService, PhotoService>();
builder.Services.AddScoped<ILiveService, LiveService>();
builder.Services.AddScoped<ISettingsService, SettingsService>();
builder.Services.AddScoped<ICalendarService, CalendarService>();
builder.Services.AddScoped<IEventSearchService, EventSearchService>();
builder.Services.AddScoped<IInvitationService, InvitationService>();
builder.Services.AddScoped<IReminderService, ReminderService>();
builder.Services.AddScoped<ITaskService, TaskService>();
builder.Services.AddScoped<IFlaggedMailService, FlaggedMailService>();
builder.Services.AddScoped<ISearchFolderService, SearchFolderService>();
builder.Services.AddScoped<IQuotaService, QuotaService>();
builder.Services.AddScoped<IContactService, ContactService>();
builder.Services.AddScoped<ISharingService, SharingService>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IQuarantineService, QuarantineService>();
builder.Services.AddScoped<ICleanUpService, CleanUpService>();
builder.Services.AddScoped<IDmarcService, DmarcService>();
builder.Services.AddScoped<ITemporaryAddressService, TemporaryAddressService>();
builder.Services.AddScoped<IProtectionService, ProtectionService>();
builder.Services.AddScoped<IMailFetchService, MailFetchService>();
builder.Services.AddScoped<IRoomService, RoomService>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<INoticeService, NoticeService>();
builder.Services.AddScoped<BrowserNotices>();

await builder.Build().RunAsync();
