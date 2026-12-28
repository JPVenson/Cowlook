using System.Data.Common;
using Cowlook.Core.Configuration;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sessions;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

/// <summary>Ends sessions past a time limit without waiting for a request, and removes what is out of date (D-104).</summary>
internal sealed partial class SessionSweeper(
    IServiceScopeFactory scopes, ChangeHub hub, SessionPolicy policy, RetentionOptions retention, TimeProvider clock, ILogger<SessionSweeper> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    public async Task SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = clock.GetUtcNow();
        var audit = services.GetRequiredService<IAuditRepository>();
        await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
        {
            var ended = await services.GetRequiredService<ISessionRepository>().EndExpiredAsync(policy, now, cancellationToken);
            foreach (var session in ended)
            {
                audit.Add(new(now, AuditEvents.SessionEnded, session.EndReason, session.PrincipalId, SessionId: session.Id));
            }

            await transaction.CommitAsync(cancellationToken);
            foreach (var session in ended)
            {
                hub.Publish(session.PrincipalId, new(EndedSession: session.Id.Value, EndReason: session.EndReason));
            }
        }

        await services.GetRequiredService<IPendingAuthorizationRepository>().DeleteExpiredAsync(now, cancellationToken);
        await audit.DeleteOlderThanAsync(now - retention.AuditLogAge, cancellationToken);
        await services.GetRequiredService<ISessionRepository>().DeleteEndedAsync(now - retention.AuditLogAge, cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (DbException exception)
            {
                LogFailure(exception.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(530, LogLevel.Warning, "Expired sessions could not be ended: {Reason}")]
    private partial void LogFailure(string reason);
}
