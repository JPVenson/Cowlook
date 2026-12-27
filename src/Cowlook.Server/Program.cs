using Cowlook.Persistence;
using Cowlook.Server;
using Cowlook.Server.Components;
using Cowlook.Server.Api;
using Cowlook.Server.Services;
using Cowlook.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var exit = StartupConfiguration.Configure(builder, args, out var checkOnly);
if (exit != 0)
{
    return exit;
}
if (checkOnly)
{
    Console.WriteLine("Hosting and session settings validated.");
    return 0;
}

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<CowlookDbContext>(options => options.UseInMemoryDatabase("cowlook-development"), ServiceLifetime.Singleton);
builder.Services.AddScoped<ICowlookRepository>(services => new CowlookRepository(
    services.GetRequiredService<CowlookDbContext>(),
    services.GetRequiredService<TimeProvider>(),
    builder.Configuration,
    services.GetRequiredService<DemoMailbox>()));
builder.Services.AddScoped<ICowlookApplicationService, CowlookApplicationService>();
builder.Services.AddScoped<ISettingsApplicationService, SettingsApplicationService>();
builder.Services.AddScoped<IDevelopmentMailboxService, DevelopmentMailboxService>();
builder.Services.AddScoped<IDevelopmentMailboxRepository, DevelopmentMailboxRepository>();
builder.Services.AddScoped<ApiRequestProtectionFilter>();
builder.Services.AddControllers(options => options.Filters.AddService<ApiRequestProtectionFilter>());
builder.Services.AddProblemDetails();
builder.Services.AddLocalization();
// The fixture is registered for controller activation in every host. Its controller is
// marked DevelopmentOnly and the action filter returns 404 outside Development.
builder.Services.AddSingleton<DemoMailbox>();
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();

var app = builder.Build();
// Materialize the EF Core model during startup. Production can replace the provider
// and migrations without changing the controller/service boundaries.
app.Services.GetRequiredService<CowlookDbContext>().Database.EnsureCreated();
app.UseExceptionHandler(error => error.Run(http =>
    ApiProblem.Create(500, "server-error").ExecuteAsync(http)));
app.UseRouting();
app.UseRequestLocalization(["en", "de"]);
app.UseMiddleware<PageProtection>();
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "cowlook" }));
app.MapStaticAssets();
app.MapControllers();
app.MapRazorComponents<App>().AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(Cowlook.Client.Routes).Assembly);
var api = app.MapCowlookApi();
app.Map("/auth/{**path}", () => Results.NotFound());
if (app.Environment.IsDevelopment())
{
    app.MapDevelopmentSignIn();
}
app.Run();
return 0;

// Test host entry point.
public partial class Program;
