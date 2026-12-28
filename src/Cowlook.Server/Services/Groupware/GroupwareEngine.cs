using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Groupware;

internal sealed partial class GroupwareEngine(
    IServiceScopeFactory scopes, IGroupwareProviderFactory providers, ObjectIndexer objects, ContactIndexer contacts, TimeProvider clock,
    ILoggerFactory loggers, ILogger<GroupwareEngine> logger) : BackgroundService, IGroupwareEngine, IPresenceFollower
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(15);

    /// <summary>How long an account stays after a request of somebody who is not noted as present.</summary>
    private static readonly TimeSpan VisitLength = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<AccountId, GroupwareActor> _actors = new();
    private readonly ConcurrentDictionary<PrincipalId, DateTimeOffset> _presence = new();
    private readonly ConcurrentDictionary<PrincipalId, Task> _activations = new();

    public void NotePresence(PrincipalScope scope)
    {
        _presence[scope.PrincipalId] = clock.GetUtcNow();
        if (_actors.Values.All(actor => actor.Scope.PrincipalId != scope.PrincipalId))
        {
            _activations.GetOrAdd(scope.PrincipalId, _ => Task.Run(() => ActivateAsync(scope)));
        }
    }

    public void Drop(AccountScope scope)
    {
        if (_actors.TryRemove(scope.AccountId, out var actor))
        {
            _ = StopAsync(actor);
        }
    }

    public Task<T> RunAsync<T>(AccountScope scope, Func<IGroupwareProviders, IServiceProvider, Task<T>> work, CancellationToken cancellationToken) =>
        GetActor(scope).RunAsync(work, cancellationToken);

    public Task SynchronizeAsync(AccountScope scope, CancellationToken cancellationToken) => GetActor(scope).SynchronizeAsync(cancellationToken);

    public GroupwareActivity GetActivity(AccountId accountId) =>
        _actors.TryGetValue(accountId, out var actor) ? actor.Activity : GroupwareActivity.Stopped;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await Task.WhenAll(_actors.Values.Select(StopAsync));
        _actors.Clear();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Round);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = clock.GetUtcNow();
            foreach (var actor in _actors.Values.Where(actor => now >= actor.KeepUntil && !IsPresent(actor.Scope.PrincipalId, now)))
            {
                Drop(actor.Scope);
            }
        }
    }

    private bool IsPresent(PrincipalId principal, DateTimeOffset now) =>
        _presence.TryGetValue(principal, out var last) && now - last <= MailboxEngine.Linger;

    private GroupwareActor GetActor(AccountScope scope) => _actors.GetOrAdd(scope.AccountId, _ => new GroupwareActor(
        scope, scopes, providers, objects, contacts, clock, loggers.CreateLogger<GroupwareActor>()) { KeepUntil = clock.GetUtcNow() + VisitLength });

    private async Task ActivateAsync(PrincipalScope scope)
    {
        try
        {
            await using var services = scopes.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
            foreach (var account in await services.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(scope, CancellationToken.None))
            {
                GetActor(account.Scope);
            }
        }
        catch (DbException exception)
        {
            LogFailure(exception.Message);
        }
        finally
        {
            _activations.TryRemove(scope.PrincipalId, out _);
        }
    }

    private async Task StopAsync(GroupwareActor actor)
    {
        try
        {
            await actor.DisposeAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogStop(exception);
        }
    }

    [LoggerMessage(720, LogLevel.Warning, "Accounts could not be read: {Reason}")]
    private partial void LogFailure(string reason);

    [LoggerMessage(721, LogLevel.Warning, "The calendars of an account did not stop properly.")]
    private partial void LogStop(Exception exception);
}
