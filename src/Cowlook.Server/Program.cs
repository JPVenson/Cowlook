using System.Data.Common;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Persistence;
using Cowlook.Server;
using Cowlook.Server.Components;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Logging;
using Cowlook.Server.Management;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Setup;

// For every regular expression without a limit of its own. The first one that is used reads it.
AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(2));

if (OperatorCommand.TryParse(args, out var command) && command is not null)
{
    return await new ManagementClient(StartupArguments.FindRootDirectory(), Console.Out, Console.Error).RunAsync(command);
}

if (args is ["setup"] && !OperatingSystem.IsWindows())
{
    return await SetupCommand.RunAsync();
}

if (StartupArguments.Parse(args) is not { } arguments)
{
    Console.Error.WriteLine(StartupArguments.Usage);
    return ExitCodes.Usage;
}

var builder = WebApplication.CreateBuilder(args);
LogFormat.Add(builder.Logging, builder.Environment.IsDevelopment());
var (options, exitCode) = StartupConfiguration.Load(builder, arguments);
if (options is null)
{
    return exitCode;
}

if (arguments.IsProbing)
{
    // Its answer is what it prints.
    builder.Logging.ClearProviders();
}

if (arguments.Process == ConfigurationProcess.Broker)
{
    return await BrokerHost.RunAsync(builder, options, arguments.IsProbing);
}

builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Services.AddCowlookPersistence(new DbConnectionStringBuilder
{
    ConnectionString = options.Storage.ConnectionString,
    ["Password"] = SecretReader.Read(options.Storage.PasswordFile)
}.ConnectionString);
if (arguments.StoreCommand is { } storeCommand)
{
    return await StoreCommands.RunAsync(builder.Services, storeCommand, Console.Out);
}

builder.Services.AddCowlookServices(options, builder.Environment.IsDevelopment());
var backEnd = options.BackEnd!; // The configuration is refused without one.
builder.Services.AddCowlookApi(backEnd.IsMailcow);
var servers = new MailServers(backEnd, options.LinkableServers);
builder.Services.AddMail(options, servers);
builder.Services.AddGroupware(options, servers);
if (arguments.IsProbing)
{
    return await ConnectionCheck.RunAsync(builder.Services, Console.Out);
}

KeyRing.Add(builder.Services, options.KeyRing);
builder.Services.AddLocalization();
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();

var app = builder.Build();
ConfigurationLog.Write(app.Logger, options);
await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<IDatabaseStartup>();
    if (!await database.PrepareAsync(app.Lifetime.ApplicationStopping))
    {
        return ExitCodes.Unavailable;
    }

    foreach (var (id, accounts) in await database.ListOtherBackEndsAsync(app.Services.GetRequiredService<MailServers>().Ids, app.Lifetime.ApplicationStopping))
    {
        ConfigurationLog.WriteOtherBackEnd(app.Logger, ConnectionCheck.DescribeOther(id, accounts));
    }
}

if (options.Hosting.TrustedProxies.Count != 0)
{
    // Without a list of proxies the framework would believe everybody.
    app.UseForwardedHeaders();
}

app.UseExceptionHandler(error => error.Run(context =>
{
    // The framework cleared the headers together with the failed response.
    ResponseHeadersMiddleware.Apply(context);
    return ApiProblems.WriteAsync(context, ApiProblems.Create(context, ProblemCodes.InternalError));
}));
app.UseRouting();
app.UseRequestLocalization(localization => localization.SetDefaultCulture(options.Ui.DefaultCulture)
    .AddSupportedCultures([.. UiOptions.ShippedCultures]).AddSupportedUICultures([.. UiOptions.ShippedCultures]));
app.UseMiddleware<ResponseHeadersMiddleware>();
app.UseMiddleware<PublicAddressMiddleware>();
app.UseMiddleware<PageProtectionMiddleware>();
app.UseMiddleware<ApiProtectionMiddleware>();
app.UseRateLimiter();
app.UseAntiforgery();

// For a watcher outside. What is wrong is in the log and in the answer to the operator's command.
app.MapGet("/status", (StatusMonitor monitor) => Results.Text(monitor.State));
app.MapGet("/" + WebManifest.Path, (UiOptions ui) => WebManifest.Create(ui));
app.Services.GetRequiredService<BrandAssets>().Map(app);
app.MapStaticAssets();
app.MapControllers();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // /openapi/v1.json
}

app.MapRazorComponents<App>().AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(Cowlook.Client.Routes).Assembly);

// An unknown path below these prefixes must not be answered with the page.
app.Map("/api/{**path}", (HttpContext context) =>
    ApiProblems.WriteAsync(context, ApiProblems.Create(context, ProblemCodes.NotFound)));
app.Map("/auth/{**path}", () => Results.NotFound());

await app.RunAsync();
return Environment.ExitCode; // set by whoever had to stop the server

/// <summary>Entry point of the test host.</summary>
public partial class Program;
