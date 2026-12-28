using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Services.Sync;

internal sealed partial class MailboxEngine(
    IServiceScopeFactory scopes, IMailStoreFactory stores, RefusedCredentials refusals, StorageGuard storage, TimeProvider clock, ILoggerFactory loggers,
    ILogger<MailboxEngine> logger, IEnumerable<IPresenceFollower> followers)
    : BackgroundService, IMailboxEngine
{
    /// <summary>How long an account stays connected after its owner was here last.</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromMinutes(12);

    private static readonly TimeSpan Round = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan VisitInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VisitLength = TimeSpan.FromMinutes(1);

    // Lazy, because the dictionary may ask for a new value twice at the same moment, and an actor begins to work as soon as it exists.
    private readonly ConcurrentDictionary<AccountId, Lazy<AccountActor>> _actors = new();
    private readonly ConcurrentDictionary<PrincipalId, DateTimeOffset> _presence = new();
    private readonly ConcurrentDictionary<PrincipalId, Task> _activations = new();

    public void NotePresence(PrincipalScope scope)
    {
        var now = clock.GetUtcNow();
        var isNew = !_presence.TryGetValue(scope.PrincipalId, out var last) || now - last > Linger;
        _presence[scope.PrincipalId] = now;
        foreach (var follower in followers)
        {
            follower.NotePresence(scope);
        }

        if (isNew || Actors.All(actor => actor.Scope.PrincipalId != scope.PrincipalId))
        {
            _activations.GetOrAdd(scope.PrincipalId, _ => Task.Run(() => ActivateAsync(scope)));
        }
    }

    public Task<T> RunAsync<T>(AccountScope scope, JobPriority priority, Func<IMailStore, IServiceProvider, Task<T>> work, CancellationToken cancellationToken) =>
        GetActor(scope).RunAsync(priority, work, cancellationToken);

    public void RequestSync(AccountScope scope, bool wantsFresh = false) => GetActor(scope).RequestSync(wantsFresh);

    public void RequestOlder(AccountScope scope, FolderId folderId) => GetActor(scope).RequestOlder(folderId);

    public void Drop(AccountScope scope) => _ = DropAsync(scope);

    public Task DropAsync(AccountScope scope)
    {
        foreach (var follower in followers)
        {
            follower.Drop(scope);
        }

        return _actors.TryRemove(scope.AccountId, out var actor) ? StopAsync(actor.Value) : Task.CompletedTask;
    }

    public AccountActivity GetActivity(AccountId accountId) => _actors.TryGetValue(accountId, out var actor) ? actor.Value.Activity : AccountActivity.Stopped;

    public IReadOnlyList<AccountActivity> ListActivities() => [.. Actors.Select(actor => actor.Activity)];

    public IReadOnlyList<AccountScope> ListPresentAccounts()
    {
        var now = clock.GetUtcNow();
        return [.. Actors.Where(actor => actor.Activity is { Sync: "live" or "backfilling" } && IsPresent(actor.Scope.PrincipalId, now))
            .Select(actor => actor.Scope)];
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await Task.WhenAll(Actors.Select(StopAsync));
        _actors.Clear();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextVisit = clock.GetUtcNow() + VisitInterval;
        using var timer = new PeriodicTimer(Round);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = clock.GetUtcNow();
            foreach (var actor in Actors.Where(actor => now >= actor.KeepUntil && !IsPresent(actor.Scope.PrincipalId, now)))
            {
                Drop(actor.Scope);
            }

            if (now >= nextVisit)
            {
                nextVisit = now + VisitInterval;
                await VisitAsync(now, stoppingToken);
            }
        }
    }

    private bool IsPresent(PrincipalId principal, DateTimeOffset now) => _presence.TryGetValue(principal, out var last) && now - last <= Linger;

    private IEnumerable<AccountActor> Actors => _actors.Values.Select(actor => actor.Value);

    private AccountActor GetActor(AccountScope scope) => _actors.GetOrAdd(scope.AccountId, _ => new(() => new AccountActor(
        scope, scopes, stores, refusals, storage, clock, loggers.CreateLogger<AccountActor>()) { KeepUntil = clock.GetUtcNow() + VisitLength })).Value;

    private async Task ActivateAsync(PrincipalScope scope)
    {
        try
        {
            await using var services = scopes.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
            foreach (var account in await services.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(scope, CancellationToken.None))
            {
                GetActor(account.Scope).RequestSync();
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

    /// <summary>Looks after the mailboxes of people who are not here, one after the other (Q12, D-124).</summary>
    private async Task VisitAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await using var services = scopes.CreateAsyncScope();
            var held = await services.ServiceProvider.GetRequiredService<IAppPasswordRepository>().ListHeldAsync(cancellationToken);
            foreach (var password in held.Where(password => !password.IsWithdrawn && !_actors.ContainsKey(password.Account.AccountId)))
            {
                var actor = GetActor(password.Account);
                actor.KeepUntil = now + VisitLength;
                actor.RequestSync();
                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }
        }
        catch (DbException exception)
        {
            LogFailure(exception.Message);
        }
    }

    private async Task StopAsync(AccountActor actor)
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

    [LoggerMessage(700, LogLevel.Warning, "Accounts could not be read: {Reason}")]
    private partial void LogFailure(string reason);

    [LoggerMessage(701, LogLevel.Warning, "An account did not stop properly.")]
    private partial void LogStop(Exception exception);
}
