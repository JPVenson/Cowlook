using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using Cowlook.Core.Configuration;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Management;

/// <summary>
/// Answers the commands of the operator and the health check of the container. It is a small web server of its own beside the
/// public one, so no mistake in a route can ever show one of these answers to the outside.
/// </summary>
internal sealed partial class ManagementListener(
    StorageOptions storage, StatusReader status, StatusMonitor monitor, OperatorService operations, IServiceScopeFactory scopes, ILoggerFactory loggers,
    ILogger<ManagementListener> logger) : IHostedService, IAsyncDisposable
{
    private readonly string _path = ManagementSocket.PathFor(storage.RootDirectory);
    private WebApplication? _application;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (await IsInUseAsync(cancellationToken))
        {
            // Another server with the same root directory. The lock of the database decides which of them may run.
            LogInUse(_path);
            return;
        }

        try
        {
            File.Delete(_path); // left behind by a process that was killed
            var builder = WebApplication.CreateEmptyBuilder(new());
            builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
            {
                kestrel.AddServerHeader = false;
                kestrel.ListenUnixSocket(_path);
            });
            builder.Services.AddSingleton(loggers);
            builder.Services.AddRoutingCore();
            var application = builder.Build();
            application.UseRouting();
            Map(application);
            await application.StartAsync(cancellationToken);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            _application = application;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SocketException)
        {
            // Mail works without it, so this is no reason not to start.
            LogFailure(_path, exception.Message);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_application is not null)
        {
            await _application.StopAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_application is not null)
        {
            await _application.DisposeAsync();
        }
    }

    private void Map(IEndpointRouteBuilder routes)
    {
        routes.MapGet(ManagementRoutes.Live, context => context.Response.WriteAsync("ok"));
        routes.MapGet(ManagementRoutes.Ready, async context =>
        {
            var readiness = await monitor.ReadReadinessAsync(context.RequestAborted);
            context.Response.StatusCode = readiness == "not-ready" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
            await context.Response.WriteAsync(readiness);
        });
        routes.MapGet(ManagementRoutes.Status, async context => await context.Response.WriteAsJsonAsync(
            await status.ReadAsync(isThorough: true, context.RequestAborted), ManagementJson.Default.SystemStatus));
        routes.MapGet(ManagementRoutes.People, async context => await context.Response.WriteAsJsonAsync(
            await operations.ListAsync(context.Request.Query["address"].FirstOrDefault(), context.RequestAborted), ManagementJson.Default.IReadOnlyListPersonStatus));

        // What has begun is brought to its end, also if somebody interrupts the command.
        MapAction(routes, ManagementRoutes.EndSessions, request => operations.EndSessionsAsync(request.Address, CancellationToken.None));
        MapAction(routes, ManagementRoutes.Purge, request => operations.PurgeAsync(request.Address, request.WithUserData, CancellationToken.None));
        routes.MapGet(ManagementRoutes.Audit, ExportAuditAsync);
    }

    private static void MapAction(IEndpointRouteBuilder routes, string route, Func<PeopleRequest, Task<int>> act) => routes.MapPost(route, async context =>
    {
        var request = await context.Request.ReadFromJsonAsync(ManagementJson.Default.PeopleRequest, context.RequestAborted);
        await context.Response.WriteAsJsonAsync(await act(request!), ManagementJson.Default.Int32);
    });

    private async Task ExportAuditAsync(HttpContext context)
    {
        var since = DateTimeOffset.Parse(context.Request.Query["since"]!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        await using var scope = scopes.CreateAsyncScope();
        var lines = scope.ServiceProvider.GetRequiredService<IOperatorRepository>().ReadAuditAsync(since.ToUniversalTime(), context.RequestAborted);
        await foreach (var line in lines.WithCancellation(context.RequestAborted))
        {
            await JsonSerializer.SerializeAsync(context.Response.Body, new AuditLine(line.At, line.Name, line.Reason, line.PrincipalId?.Value, line.AccountId?.Value,
                line.SessionId?.Value, line.ClientAddress, line.UserAgent, line.Detail), AuditJson.Default.AuditLine, context.RequestAborted);
            await context.Response.WriteAsync("\n", context.RequestAborted);
        }
    }

    private async Task<bool> IsInUseAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await ManagementSocket.ConnectAsync(_path, cancellationToken);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    [LoggerMessage(120, LogLevel.Warning, "Another server answers at {Path}. The commands of the operator reach that one.")]
    private partial void LogInUse(string path);

    [LoggerMessage(121, LogLevel.Error, "The commands of the operator do not work, because {Path} cannot be opened: {Reason}")]
    private partial void LogFailure(string path, string reason);
}
