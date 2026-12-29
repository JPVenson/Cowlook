using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Calendar;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Groupware;

internal sealed partial class GroupwareEngine(
    IServiceScopeFactory scopes, MailServers servers, IGroupwareProviderFactory providers, CalendarSourceOpener sources, ICalendarObjectParser parser, ObjectIndexer objects, ContactIndexer contacts,
    TimeProvider clock, ILoggerFactory loggers, ILogger<GroupwareEngine> logger) : BackgroundService, IGroupwareEngine, IPresenceFollower
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(15);

    /// <summary>How long an account stays after a request of somebody who is not noted as present.</summary>
    private static readonly TimeSpan VisitLength = TimeSpan.FromMinutes(1);

    private readonly ActorSet<GroupwareActor> _actors = new(
        scope => new(scope, scopes, providers, sources, parser, objects, contacts, clock, loggers.CreateLogger<GroupwareActor>()) { KeepUntil = clock.GetUtcNow() + VisitLength },
        exception => LogStop(logger, exception));
    private readonly ConcurrentDictionary<PrincipalId, DateTimeOffset> _presence = new();
    private readonly ConcurrentDictionary<PrincipalId, Task> _activations = new();

    /// <summary>People with an account that does not work yet, or not any more, although their others may.</summary>
    private readonly ConcurrentDictionary<PrincipalId, bool> _waiting = new();

    public void NotePresence(PrincipalScope scope)
    {
        _presence[scope.PrincipalId] = clock.GetUtcNow();
        if (_waiting.ContainsKey(scope.PrincipalId) || _actors.Running.All(actor => actor.Scope.PrincipalId != scope.PrincipalId))
        {
            _activations.GetOrAdd(scope.PrincipalId, _ => Task.Run(() => ActivateAsync(scope)));
        }
    }

    public void Visit(PrincipalScope scope) => _activations.GetOrAdd(scope.PrincipalId, _ => Task.Run(() => ActivateAsync(scope)));

    public void NoteAccount(PrincipalScope scope)
    {
        _waiting[scope.PrincipalId] = true;
        NotePresence(scope);
    }

    public void Drop(AccountScope scope)
    {
        _waiting[scope.PrincipalId] = true;
        _ = _actors.StopAsync(scope.AccountId);
    }

    public Task<T> RunAsync<T>(AccountScope scope, Func<IGroupwareProviders, IServiceProvider, Task<T>> work, CancellationToken cancellationToken) =>
        GetActor(scope).RunAsync(work, cancellationToken);

    public Task SynchronizeAsync(AccountScope scope, CancellationToken cancellationToken) => GetActor(scope).SynchronizeAsync(cancellationToken);

    public GroupwareActivity GetActivity(AccountId accountId) => _actors.Find(accountId)?.Activity ?? GroupwareActivity.Stopped;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await _actors.CloseAsync();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Round);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = clock.GetUtcNow();
            foreach (var actor in _actors.Running.Where(actor => now >= actor.KeepUntil && !IsPresent(actor.Scope.PrincipalId, now)))
            {
                Drop(actor.Scope);
            }
        }
    }

    private bool IsPresent(PrincipalId principal, DateTimeOffset now) =>
        _presence.TryGetValue(principal, out var last) && now - last <= MailboxEngine.Linger;

    private GroupwareActor GetActor(AccountScope scope) =>
        _actors.GetOrStart(scope) ?? throw new ProviderException(ProviderErrorKind.AuthenticationUnavailable, "cowlook is stopping.");

    private async Task ActivateAsync(PrincipalScope scope)
    {
        // First, so that an account that comes meanwhile is found by the next one.
        _waiting.TryRemove(scope.PrincipalId, out _);
        try
        {
            await using var services = scopes.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
            foreach (var account in await services.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(scope, CancellationToken.None))
            {
                if (servers.Find(account.BackEndId)?.HasCalendars == true)
                {
                    _actors.GetOrStart(account.Scope);
                }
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

    [LoggerMessage(720, LogLevel.Warning, "Accounts could not be read: {Reason}")]
    private partial void LogFailure(string reason);

    [LoggerMessage(721, LogLevel.Warning, "The calendars of an account did not stop properly.")]
    private static partial void LogStop(ILogger logger, Exception exception);
}
