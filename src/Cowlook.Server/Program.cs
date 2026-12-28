using System.Data.Common;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Persistence;
using Cowlook.Server;
using Cowlook.Server.Components;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;

var builder = WebApplication.CreateBuilder(args);
var (options, process, exitCode) = StartupConfiguration.Load(builder, args);
if (options is null)
{
    return exitCode;
}

if (process == ConfigurationProcess.Broker)
{
    return await BrokerHost.RunAsync(builder, options);
}

builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Services.AddCowlookPersistence(new DbConnectionStringBuilder
{
    ConnectionString = options.Storage.ConnectionString,
    ["Password"] = SecretReader.Read(options.Storage.PasswordFile)
}.ConnectionString);
builder.Services.AddCowlookServices(options);
builder.Services.AddCowlookApi(builder.Environment.IsDevelopment(), hasMailcow: options.BackEnd is not null);
if (options.BackEnd is { } backEnd)
{
    builder.Services.AddMailcowAccess(backEnd, options.Broker);
}

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDevelopmentPreview();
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
app.UseMiddleware<PageProtectionMiddleware>();
app.UseMiddleware<ApiProtectionMiddleware>();
app.UseRateLimiter();
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "cowlook" }));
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
