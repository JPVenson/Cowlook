using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Management;

/// <summary>What the operator can ask the broker. It is not at the port, because the server reaches that one.</summary>
internal sealed class BrokerListener(StorageOptions storage, IGrantSweeper sweeper, ILoggerFactory loggers)
    : OperatorListener(ManagementSocket.PathFor(BrokerHost.DirectoryOf(storage.RootDirectory)), loggers)
{
    protected override void Map(IEndpointRouteBuilder routes) => routes.MapPost(ManagementRoutes.Sweep, async context => await context.Response.WriteAsJsonAsync(
        await sweeper.SweepAsync(context.Request.Query.ContainsKey(ManagementRoutes.Everywhere), context.RequestAborted), ManagementJson.Default.SweepResult));
}
