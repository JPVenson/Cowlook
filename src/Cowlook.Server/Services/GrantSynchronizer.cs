using System.Data.Common;
using Cowlook.Core.Broker;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

/// <summary>
/// Tells the broker every minute which app passwords the server holds, ends the access it reports as over, and gives back
/// what nobody wants any more.
/// </summary>
internal sealed partial class GrantSynchronizer(
    IServiceScopeFactory scopes, SystemScopeRunner runner, IBroker broker, TimeProvider clock, ILogger<GrantSynchronizer> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <summary>What is due within a day still leaves after the person has signed out everywhere (D-105).</summary>
    private static readonly TimeSpan PendingGrace = TimeSpan.FromDays(1);

    /// <summary>One of <c>ok</c>, <c>unreachable</c>, <c>keyRefused</c>, or <c>brokerUnavailable</c>.</summary>
    public string State { get; private set; } = "ok";

    public async Task SynchronizeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AppPasswordDto> held;
        IReadOnlySet<AccountId> pending;
        await using (var services = scopes.CreateAsyncScope())
        {
            held = await services.ServiceProvider.GetRequiredService<IAppPasswordRepository>().ListHeldAsync(cancellationToken);
            pending = await services.ServiceProvider.GetRequiredService<IOutboxRepository>().ListAccountsWithPendingAsync(clock.GetUtcNow() + PendingGrace, cancellationToken);
        }

        foreach (var password in held.Where(password => password.IsWithdrawn && !IsStillUsed(password)))
        {
            await broker.ReleaseAsync(password.GrantId, cancellationToken);
            await runner.RunAsync<IAccessService>(new SystemScope(password.Account),
                access => access.EndAsync(password.Account, password.GrantId, AccessService.Released, cancellationToken));
        }

        var current = held.Where(password => !password.IsWithdrawn || IsStillUsed(password)).ToDictionary(password => password.GrantId, StringComparer.Ordinal);
        var result = await broker.SyncAsync([.. current.Keys], cancellationToken);
        foreach (var ended in result.Ended)
        {
            if (current.TryGetValue(ended.GrantId, out var password))
            {
                LogEnded(ended.GrantId, ended.Reason);
                await runner.RunAsync<IAccessService>(new SystemScope(password.Account),
                    access => access.EndAsync(password.Account, ended.GrantId, ended.Reason, cancellationToken));
            }
        }

        State = result.Mailcow;

        // Without a secret there is nothing left to use.
        bool IsStillUsed(AppPasswordDto password) => password.ProtectedSecret.Length != 0 && pending.Contains(password.Account.AccountId);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await SynchronizeAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is BrokerUnavailableException or DbException)
            {
                State = "brokerUnavailable";
                LogUnavailable(exception.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(521, LogLevel.Information, "Grant {GrantId} is over: {Reason}.", EventName = "GrantEnded")]
    private partial void LogEnded(string grantId, string reason);

    [LoggerMessage(522, LogLevel.Warning, "The broker could not be told what the server holds: {Reason}", EventName = "BrokerUnavailable")]
    private partial void LogUnavailable(string reason);
}
