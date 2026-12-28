using System.Globalization;
using System.Text.Json;
using Cowlook.Core.Configuration;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Management;

/// <summary>What the operator can ask the server, and the health check of the container.</summary>
internal sealed class ManagementListener(
    StorageOptions storage, StatusReader status, StatusMonitor monitor, OperatorService operations, IServiceScopeFactory scopes, ILoggerFactory loggers)
    : OperatorListener(ManagementSocket.PathFor(storage.RootDirectory), loggers)
{
    protected override void Map(IEndpointRouteBuilder routes)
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
}
