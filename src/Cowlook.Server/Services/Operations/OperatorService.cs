using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// What the operator can do about people from the command line (architecture/12, section 7.2). Whoever reaches this has the
/// machine already, so nothing is asked here. Every action is in the audit log.
/// </summary>
internal sealed partial class OperatorService(
    IServiceScopeFactory scopes, AccountCleaner cleaner, GrantSynchronizer grants, IMailboxEngine engine, OutboxWorker outbox, ChangeHub hub, TimeProvider clock,
    ILogger<OperatorService> logger)
{
    /// <param name="address">Null lists everybody.</param>
    public async Task<IReadOnlyList<PersonStatus>> ListAsync(string? address, CancellationToken cancellationToken) =>
        [.. (await FindAsync(address, cancellationToken)).Select(person => new PersonStatus(person.Address, person.DisplayName, person.Account.PrincipalId.Value,
            person.Account.AccountId.Value, person.CreatedAt, person.LastSignInAt, person.LastActivityAt, person.Sessions, person.HasAccess, person.Folders, person.Messages,
            person.Drafts, person.WaitingSends, person.UndecidedSends, engine.GetActivity(person.Account.AccountId) is var activity ? activity.Sync : "",
            activity.Connection, activity.Reason, activity.Since))];

    /// <summary>
    /// Ends all sessions and gives the access back at once. A message that waits for its time goes back to the drafts, because
    /// nothing may leave without access (D-122).
    /// </summary>
    /// <param name="address">Null means everybody.</param>
    /// <returns>How many people it concerned.</returns>
    public async Task<int> EndSessionsAsync(string? address, CancellationToken cancellationToken)
    {
        var people = await FindAsync(address, cancellationToken);
        foreach (var person in people)
        {
            var scope = new PrincipalScope(person.Account.PrincipalId);
            await using var services = scopes.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
            var now = clock.GetUtcNow();
            await using (var transaction = await services.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
            {
                await services.ServiceProvider.GetRequiredService<ISessionRepository>().EndAllAsync(scope, SignInReasons.Operator, now, cancellationToken);
                await services.ServiceProvider.GetRequiredService<IAppPasswordRepository>().WithdrawAsync(scope, atOnce: true, cancellationToken);
                await services.ServiceProvider.GetRequiredService<IOutboxRepository>().BringForwardAsync(scope, now, cancellationToken);
                services.ServiceProvider.GetRequiredService<IAuditRepository>().Add(new(now, AuditEvents.SessionsRevoked, SignInReasons.Operator, scope.PrincipalId));
                await transaction.CommitAsync(cancellationToken);
            }

            engine.Drop(person.Account);
            hub.Publish(scope.PrincipalId, new(EndReason: SignInReasons.Operator));
        }

        outbox.Wake();
        try
        {
            await grants.SynchronizeAsync(cancellationToken);
        }
        catch (BrokerUnavailableException exception)
        {
            // The server has no access any more. mailcow forgets the app passwords as soon as the broker is back.
            LogBroker(exception.Message);
        }

        return people.Count;
    }

    /// <summary>Removes the copies of the mail, or the people with everything cowlook has of them.</summary>
    /// <param name="address">Null means everybody.</param>
    /// <returns>How many people it concerned.</returns>
    public async Task<int> PurgeAsync(string? address, bool withUserData, CancellationToken cancellationToken)
    {
        var people = await FindAsync(address, cancellationToken);
        foreach (var person in people)
        {
            await (withUserData
                ? cleaner.RemoveAsync(new(person.Account.PrincipalId), AccountCleaner.Operator, cancellationToken)
                : cleaner.PurgeAsync(person.Account, AccountCleaner.Operator, cancellationToken));
        }

        return people.Count;
    }

    private async Task<IReadOnlyList<PrincipalOverviewDto>> FindAsync(string? address, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        return await services.ServiceProvider.GetRequiredService<IOperatorRepository>().ListPrincipalsAsync(address?.ToLowerInvariant(), cancellationToken);
    }

    [LoggerMessage(950, LogLevel.Warning, "The broker has not been told yet that access was withdrawn: {Reason}")]
    private partial void LogBroker(string reason);
}
