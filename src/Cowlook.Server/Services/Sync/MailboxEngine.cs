using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Services.Sync;

internal sealed partial class MailboxEngine(
    IServiceScopeFactory scopes, IMailStoreFactory stores, RefusedCredentials refusals, StorageGuard storage, ConnectionBudget budget, TimeProvider clock,
    ILoggerFactory loggers,    ILogger<MailboxEngine> logger, IEnumerable<IPresenceFollower> followers)
    : BackgroundService, IMailboxEngine
{
    /// <summary>How long an account stays connected after its owner was here last.</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromMinutes(12);

    private static readonly TimeSpan Round = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan VisitInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VisitLength = TimeSpan.FromMinutes(1);

    private readonly ActorSet<AccountActor> _actors = new(
        scope => new(scope, scopes, stores, refusals, storage, budget, clock, loggers.CreateLogger<AccountActor>()) { KeepUntil = clock.GetUtcNow() + VisitLength },
        exception => LogStop(logger, exception));
    private readonly ConcurrentDictionary<PrincipalId, DateTimeOffset> _presence = new();
    private readonly ConcurrentDictionary<PrincipalId, Task> _activations = new();

    /// <summary>People with an account that does not work any more, although their others may.</summary>
    private readonly ConcurrentDictionary<PrincipalId, bool> _waiting = new();

    /// <summary>People who are told about new mail wherever they are.</summary>
    private volatile IReadOnlySet<PrincipalId> _awaited = new HashSet<PrincipalId>();

    public void SetAwaited(IReadOnlySet<PrincipalId> people)
    {
        var added = people.Except(_awaited).ToArray();
        _awaited = people;
        if (added.Length != 0)
        {
            _ = Task.Run(async () =>
            {
                // After a start that may be everybody.
                foreach (var person in added)
                {
                    await _activations.GetOrAdd(person, _ => ActivateAsync(new(person)));
                }
            });
        }
    }

    public void NotePresence(PrincipalScope scope)
    {
        var now = clock.GetUtcNow();
        var isNew = !_presence.TryGetValue(scope.PrincipalId, out var last) || now - last > Linger;
        _presence[scope.PrincipalId] = now;
        foreach (var follower in followers)
        {
            follower.NotePresence(scope);
        }

        if (isNew || _waiting.ContainsKey(scope.PrincipalId) || _actors.Running.All(actor => actor.Scope.PrincipalId != scope.PrincipalId))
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

        _waiting[scope.PrincipalId] = true;
        return _actors.StopAsync(scope.AccountId);
    }

    public AccountActivity GetActivity(AccountId accountId) => _actors.Find(accountId)?.Activity ?? AccountActivity.Stopped;

    public IReadOnlyList<AccountActivity> ListActivities() => [.. _actors.Running.Select(actor => actor.Activity)];

    public IReadOnlyList<AccountScope> ListPresentAccounts()
    {
        var now = clock.GetUtcNow();
        return [.. _actors.Running.Where(actor => actor.Activity is { Sync: "live" or "backfilling" } && IsPresent(actor.Scope.PrincipalId, now))
            .Select(actor => actor.Scope)];
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        budget.Wanted -= MakeRoom;
        await base.StopAsync(cancellationToken);
        await _actors.CloseAsync();
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        budget.Wanted += MakeRoom;
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextVisit = clock.GetUtcNow() + VisitInterval;
        using var timer = new PeriodicTimer(Round);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = clock.GetUtcNow();
            foreach (var actor in _actors.Running.Where(actor => now >= actor.KeepUntil && !IsPresent(actor.Scope.PrincipalId, now) && !_awaited.Contains(actor.Scope.PrincipalId)))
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

    /// <summary>
    /// Somebody needs a connection and there is none left. What is missed least goes first: one that has nothing to do, then a mailbox whose
    /// owner has gone, then one that only waits for news.
    /// </summary>
    private void MakeRoom()
    {
        var now = clock.GetUtcNow();
        var actors = _actors.Running.OrderBy(actor => _presence.GetValueOrDefault(actor.Scope.PrincipalId)).ToList();
        if (actors.Exists(actor => actor.TryYield()))
        {
            return;
        }

        if (actors.Find(actor => actor.IsIdle && !IsPresent(actor.Scope.PrincipalId, now)) is { } left)
        {
            Drop(left.Scope);
            return;
        }

        actors.Exists(actor => actor.TryStopWatching());
    }

    private AccountActor GetActor(AccountScope scope) => _actors.GetOrStart(scope) ?? throw new BackEndUnavailableException("cowlook is stopping.");

    private async Task ActivateAsync(PrincipalScope scope)
    {
        // First, so that an account that stops meanwhile is found by the next one.
        _waiting.TryRemove(scope.PrincipalId, out _);
        try
        {
            foreach (var account in await ListAccountsAsync(scope, CancellationToken.None))
            {
                _actors.GetOrStart(account.Scope)?.RequestSync();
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

    private async Task<IReadOnlyList<AccountDto>> ListAccountsAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
        return await services.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(scope, cancellationToken);
    }

    /// <summary>
    /// Looks after the mailboxes of people who are not here, one after the other (Q12, D-124). Added ones are among them for as long as their
    /// owner may use cowlook.
    /// </summary>
    private async Task VisitAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<AppPasswordDto> held;
            await using (var services = scopes.CreateAsyncScope())
            {
                held = await services.ServiceProvider.GetRequiredService<IAppPasswordRepository>().ListHeldAsync(cancellationToken);
            }

            foreach (var password in held.Where(password => !password.IsWithdrawn))
            {
                foreach (var account in (await ListAccountsAsync(new(password.Account.PrincipalId), cancellationToken)).Where(account => _actors.Find(account.Id) is null))
                {
                    var actor = GetActor(account.Scope);
                    actor.KeepUntil = now + VisitLength;
                    actor.RequestSync();
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
                }
            }
        }
        catch (DbException exception)
        {
            LogFailure(exception.Message);
        }
    }

    [LoggerMessage(700, LogLevel.Warning, "Accounts could not be read: {Reason}")]
    private partial void LogFailure(string reason);

    [LoggerMessage(701, LogLevel.Warning, "An account did not stop properly.")]
    private static partial void LogStop(ILogger logger, Exception exception);
}
