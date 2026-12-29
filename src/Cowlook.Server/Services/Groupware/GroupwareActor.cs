using System.Data.Common;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Everything one account does at its calendar server: one pass of the synchronisation and one write at a time.</summary>
internal sealed partial class GroupwareActor : IAsyncDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan BookInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AfterRefusal = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopes;
    private readonly IGroupwareProviderFactory _factory;
    private readonly CalendarSourceOpener _sources;
    private readonly ICalendarObjectParser _parser;
    private readonly GroupwareReader _reader;
    private readonly TimeProvider _clock;
    private readonly ILogger<GroupwareActor> _logger;
    private readonly SemaphoreSlim _writes = new(1);
    private readonly SemaphoreSlim _passes = new(1);
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopped;
    private readonly Task _work;
    private CombinedProviders? _providers;
    private DateTimeOffset _nextBooks;

    public GroupwareActor(AccountScope scope, IServiceScopeFactory scopes, IGroupwareProviderFactory providers, CalendarSourceOpener sources, ICalendarObjectParser parser,
        ObjectIndexer objects, ContactIndexer contacts, TimeProvider clock, ILogger<GroupwareActor> logger)
    {
        (Scope, _scopes, _factory, _sources, _parser, _clock, _logger, _stopped) = (scope, scopes, providers, sources, parser, clock, logger, _stop.Token);
        _reader = new(scope, scopes, objects, contacts, clock);
        _work = Task.Run(WorkAsync);
    }

    public AccountScope Scope { get; }

    /// <summary>Until then the account stays, whether somebody is here or not.</summary>
    public DateTimeOffset KeepUntil { get; init; }

    public GroupwareActivity Activity { get; private set; } = new("starting");

    public Task<T> RunAsync<T>(Func<IGroupwareProviders, IServiceProvider, Task<T>> work, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        var hasTurn = false;
        try
        {
            await _writes.WaitAsync(_stopped);
            hasTurn = true;
            var providers = await OpenAsync();
            await _reader.PrepareAsync(providers.Calendars, _stopped);
            await using var scope = _scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(Scope));
            return await work(providers, scope.ServiceProvider);
        }
        catch (OperationCanceledException exception) when (_stopped.IsCancellationRequested)
        {
            throw new ProviderException(ProviderErrorKind.AuthenticationUnavailable, "The account is not active any more.", innerException: exception);
        }
        finally
        {
            if (hasTurn)
            {
                _writes.Release();
            }
        }
    }, CancellationToken.None).WaitAsync(cancellationToken);

    public Task SynchronizeAsync(CancellationToken cancellationToken) => PassAsync(withBooks: true).WaitAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _work.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _stop.Dispose();
        _providers?.Dispose();
    }

    private async Task WorkAsync()
    {
        var failures = 0;
        while (!_stopped.IsCancellationRequested)
        {
            var pause = Interval;
            try
            {
                await PassAsync(_clock.GetUtcNow() >= _nextBooks);
                failures = 0;
            }
            catch (ProviderException exception)
            {
                pause = exception.Kind == ProviderErrorKind.AuthenticationFailed ? AfterRefusal
                    : exception.RetryAfter ?? TimeSpan.FromTicks(Math.Min(LongestPause.Ticks, ShortestPause.Ticks << Math.Min(failures, 8)));
                failures++;
                LogFailure(Scope.AccountId.Value, exception.Message);
            }
            catch (DbException exception)
            {
                pause = ShortestPause;
                LogFailure(Scope.AccountId.Value, exception.Message);
            }
            catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
            {
                pause = LongestPause;
                LogUnexpected(exception, Scope.AccountId.Value);
            }
            catch (OperationCanceledException)
            {
                // The account stops, or a request took too long. The loop decides.
            }

            await Task.Delay(pause, _clock, _stopped).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task PassAsync(bool withBooks)
    {
        await _passes.WaitAsync(_stopped);
        try
        {
            await _reader.RunAsync(await OpenAsync(), withBooks, () => Activity = Activity with { State = "loading" }, _stopped);
            _nextBooks = withBooks ? _clock.GetUtcNow() + BookInterval : _nextBooks;
            Activity = new("current", _clock.GetUtcNow());
            await RepairAsync();
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
        {
            Activity = new("failed", Activity.CheckedAt, exception is ProviderException failure ? ProviderProblems.CodeOf(failure.Kind) : ProblemCodes.InternalError);
            throw;
        }
        finally
        {
            _passes.Release();
        }
    }

    private async Task RepairAsync()
    {
        await using (var scope = _scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(Scope));
            if (await scope.ServiceProvider.GetRequiredService<ICalendarItemRepository>().ListSplitsAsync(Scope, _stopped) is [])
            {
                return;
            }
        }

        // With the turn of the account. A series that is being divided right now is in order when the turn comes.
        await RunAsync(async (providers, services) =>
        {
            await services.GetRequiredService<SplitRepair>().RunAsync(providers, services, Scope);
            return true;
        }, _stopped);
    }

    /// <summary>The same one every time: it knows where the calendars are and which password was refused.</summary>
    private async Task<IGroupwareProviders> OpenAsync()
    {
        if (_providers is { } known)
        {
            return known;
        }

        await using var scope = _scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(Scope));
        var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(new(Scope.PrincipalId), _stopped)).Single(item => item.Id == Scope.AccountId);
        if (account.BackEndId != scope.ServiceProvider.GetRequiredService<MailServers>().Own.Id)
        {
            throw new ProviderException(ProviderErrorKind.NotSupported, "An added mailbox has no calendars and contacts.");
        }

        var opened = _factory.Open(new(account.Address, new GroupwareCredentialSource(Scope, _scopes, _logger)));
        var combined = new CombinedProviders(new(Scope, opened.Calendars, _sources, _parser, _scopes, _clock, _logger), opened.Contacts);
        return Interlocked.CompareExchange(ref _providers, combined, null) ?? combined;
    }

    [LoggerMessage(723, LogLevel.Warning, "The calendars of account {AccountId} cannot be read: {Reason}")]
    private partial void LogFailure(Guid accountId, string reason);

    [LoggerMessage(724, LogLevel.Error, "Reading the calendars of account {AccountId} failed unexpectedly.")]
    private partial void LogUnexpected(Exception exception, Guid accountId);
}
