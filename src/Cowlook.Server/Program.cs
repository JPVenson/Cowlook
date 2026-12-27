using Cowlook.Contracts;
using Cowlook.Persistence;
using Cowlook.Server;
using Cowlook.Server.Components;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;

var builder = WebApplication.CreateBuilder(args);
var exitCode = StartupConfiguration.Load(builder, args, out var checkOnly, out var options);
if (options is null)
{
    return exitCode;
}

if (checkOnly)
{
    Console.WriteLine("Hosting, session and storage settings validated.");
    return ExitCodes.Success;
}

builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Services.AddCowlookPersistence(options.Storage.CreateConnectionString());
builder.Services.AddCowlookServices(options);
builder.Services.AddCowlookApi(builder.Environment.IsDevelopment());
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDevelopmentPreview();
}

builder.Services.AddLocalization();
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<IDatabaseStartup>();
    if (!await database.PrepareAsync(app.Lifetime.ApplicationStopping))
    {
        return ExitCodes.Unavailable;
    }
}

app.UseExceptionHandler(error => error.Run(context =>
{
    // The framework cleared the headers together with the failed response.
    ResponseHeadersMiddleware.Apply(context);
    return ApiProblems.WriteAsync(context, ApiProblems.Create(context, ProblemCodes.InternalError));
}));
app.UseRouting();
app.UseRequestLocalization(["en", "de"]);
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
