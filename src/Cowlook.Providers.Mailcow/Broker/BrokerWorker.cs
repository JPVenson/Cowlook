using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>Lets the keeper do what is due. A failure of one round never ends the process.</summary>
internal sealed partial class BrokerWorker(GrantKeeper keeper, TimeProvider clock, ILogger<BrokerWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        keeper.RecoverAfterStart();
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await keeper.WorkAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailure(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(620, LogLevel.Error, "A round of the broker failed.")]
    private partial void LogFailure(Exception exception);
}
