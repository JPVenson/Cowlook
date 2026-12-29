using System.Data.Common;
using System.Runtime.CompilerServices;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// One calendar source while somebody is here: its connection, and which of its calendars are still to be read. It is asked seldom,
/// and a failure is noted at the source and disturbs nobody else.
/// </summary>
/// <param name="save">Stores a new state.</param>
internal sealed partial class CalendarSource(
    Guid id, CalendarSourceOpener opener, Func<CalendarSourceDto, CalendarSourceStateDto, Task> save, TimeProvider clock, ILogger logger) : IDisposable
{
    /// <summary>A file is fetched as a whole every time. A server only says what has changed.</summary>
    public static readonly TimeSpan WebInterval = TimeSpan.FromHours(3);
    public static readonly TimeSpan ServerInterval = TimeSpan.FromMinutes(5);

    /// <summary>Nobody else is asked for them.</summary>
    public static readonly TimeSpan BirthdayInterval = TimeSpan.FromMinutes(1);

    /// <summary>Somebody else decides how much there is, and all of it lands in the store.</summary>
    private const int MaxCalendars = 100;
    private const int MaxEntries = 20_000;

    private static readonly TimeSpan LongestPause = TimeSpan.FromHours(6);

    /// <summary>A password does not become right by itself, and many servers lock out whoever tries too often.</summary>
    private static readonly TimeSpan AfterRefusal = TimeSpan.FromDays(1);

    /// <summary>What cowlook does with calendars of another server. It invites nobody from there and leaves the calendars themselves alone.</summary>
    private const CalendarCapabilities Usable = CalendarCapabilities.WriteEvents | CalendarCapabilities.FloatingTimes | CalendarCapabilities.FreeFormRecurrence
        | CalendarCapabilities.ExtraDates | CalendarCapabilities.ShowAsExtended | CalendarCapabilities.Classification | CalendarCapabilities.Categories | CalendarCapabilities.Attachments;

    private readonly string _prefix = CalendarSourceKey.PrefixOf(id);
    private readonly SemaphoreSlim _gate = new(1);
    private readonly HashSet<string> _unread = new(StringComparer.Ordinal);
    private CalendarSourceDto? _source;
    private IExternalCalendars? _connection;
    private IReadOnlyList<RemoteCalendar>? _listed;

    /// <summary>The calendars as they are known, read anew if it is time.</summary>
    /// <param name="stored">What the store has, for the first time after a start.</param>
    public async Task<IReadOnlyList<RemoteCalendar>> ListAsync(CalendarSourceDto source, IReadOnlyList<RemoteCalendar> stored, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Follow(source);
            var known = _listed ?? stored;
            var state = _source!.State;
            var isMissing = known.Count == 0 && _listed is null && state.Problem is null;
            var now = Now();
            if (now < state.NextAt && !isMissing)
            {
                return known;
            }

            try
            {
                var connection = await ConnectAsync(cancellationToken);
                var found = await connection.Provider.ListCalendarsAsync(cancellationToken);
                if (found.Count > MaxCalendars)
                {
                    throw new ProviderException(ProviderErrorKind.LimitExceeded, "There are too many calendars.");
                }

                _listed = [.. found.Select(Adopt)];
                lock (_unread)
                {
                    _unread.Clear();
                    _unread.UnionWith(_listed.Select(calendar => calendar.Key));
                }

                await SaveAsync(state with { TriedAt = now, NextAt = now + IntervalOf(source.Kind) });
                await NoteReadAsync(null);
                return _listed;
            }
            catch (Exception exception) when (IsOfSource(exception))
            {
                await NoteFailureAsync(exception);
                return known;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken)
    {
        if (_connection is not { } connection || !IsUnread(calendarKey))
        {
            return [];
        }

        try
        {
            return [.. (await connection.Provider.QueryRangeAsync(CalendarSourceKey.InnerOf(calendarKey), window, contents, cancellationToken)).Select(Outward)];
        }
        catch (Exception exception) when (IsOfSource(exception) && exception is not ProviderException { Kind: ProviderErrorKind.NotFound })
        {
            await (IsCurrent(connection) ? NoteFailureAsync(exception) : Task.CompletedTask);
            return [];
        }
    }

    /// <summary>Yields nothing at all if it is not time for this calendar, or if the source fails.</summary>
    public async IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_connection is not { } connection || !IsUnread(request.CollectionKey))
        {
            yield break;
        }

        var cache = new InnerCache(request.Cache);
        var inner = request with { CollectionKey = CalendarSourceKey.InnerOf(request.CollectionKey), Cache = cache };
        var added = 0;
        await using var batches = connection.Provider.SyncAsync(inner, cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            try
            {
                if (!await batches.MoveNextAsync())
                {
                    break;
                }

                added += batches.Current.Upserts.Count(item => !cache.Known.Contains(item.Key));
                if (cache.Known.Count + added > MaxEntries)
                {
                    throw new ProviderException(ProviderErrorKind.LimitExceeded, "The calendar has too many entries.");
                }
            }
            catch (Exception exception) when (IsOfSource(exception) && exception is not ProviderException { Kind: ProviderErrorKind.NotFound })
            {
                await (IsCurrent(connection) ? NoteFailureAsync(exception) : Task.CompletedTask);
                yield break;
            }

            var batch = batches.Current;
            yield return batch with { Upserts = [.. batch.Upserts.Select(Outward)], RemovedKeys = [.. batch.RemovedKeys.Select(key => _prefix + key)] };
        }

        await (IsCurrent(connection) ? NoteReadAsync(request.CollectionKey) : Task.CompletedTask);
    }

    /// <summary>Does something at the source at the wish of the person, who also gets to know if it fails.</summary>
    public async Task<T> UseAsync<T>(CalendarSourceDto source, Func<ICalendarProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        IExternalCalendars connection;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Follow(source);
            connection = await ConnectAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        return await work(connection.Provider);
    }

    public RemoteObject Outward(RemoteObject item) => item with { Key = _prefix + item.Key };

    public void Dispose()
    {
        _connection?.Dispose();
        _gate.Dispose();
    }

    /// <summary>Another address or password needs another connection.</summary>
    private void Follow(CalendarSourceDto source)
    {
        if (_source is { } before && !before.ProtectedAccess.AsSpan().SequenceEqual(source.ProtectedAccess))
        {
            (_connection, _listed) = (null, null);
        }
        else if (_source?.State is { } state && state.TriedAt > (source.State.TriedAt ?? DateTimeOffset.MinValue))
        {
            // The row was read before somebody else has noted this.
            source = source with { State = state };
        }

        _source = source;
    }

    /// <summary>What comes over a connection from before the address or password was changed says nothing about the new one.</summary>
    private bool IsCurrent(IExternalCalendars connection) => ReferenceEquals(connection, _connection);

    /// <summary>As exact as the store, so that a time can be compared with the one that was stored.</summary>
    private DateTimeOffset Now() => DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());

    private async Task<IExternalCalendars> ConnectAsync(CancellationToken cancellationToken) => _connection ??= await opener.OpenAsync(_source!, cancellationToken);

    private static TimeSpan IntervalOf(CalendarSourceKind kind) => kind switch
    {
        CalendarSourceKind.Web or CalendarSourceKind.Holidays => WebInterval,
        CalendarSourceKind.Birthdays => BirthdayInterval,
        _ => ServerInterval
    };

    private RemoteCalendar Adopt(RemoteCalendar calendar) => _source!.Kind != CalendarSourceKind.Server
        ? calendar with { Key = _prefix + calendar.Key, Name = _source.Name }
        : calendar with
        {
            Key = _prefix + calendar.Key, Kind = CalendarKind.External, OwnerAddress = null, Capabilities = calendar.Capabilities & Usable
        };

    private bool IsUnread(string calendarKey)
    {
        lock (_unread)
        {
            return _unread.Contains(calendarKey);
        }
    }

    /// <summary>The source is in order again only when all of its calendars were read.</summary>
    private Task NoteReadAsync(string? calendarKey)
    {
        lock (_unread)
        {
            if ((calendarKey is not null && !_unread.Remove(calendarKey)) || _unread.Count != 0)
            {
                return Task.CompletedTask;
            }
        }

        return SaveAsync(_source!.State with { ReadAt = Now(), Failures = 0, Problem = null });
    }

    /// <summary>
    /// Whatever goes wrong with the answers of a stranger's server is a failure of this source and of nothing else. The own store is
    /// another matter.
    /// </summary>
    private static bool IsOfSource(Exception exception) => exception is not (OutOfMemoryException or OperationCanceledException or DbException);

    private Task NoteFailureAsync(Exception exception)
    {
        if (exception is not ProviderException { Kind: not ProviderErrorKind.Bug })
        {
            LogUnexpected(exception, id);
        }

        var failure = exception as ProviderException;
        lock (_unread)
        {
            _unread.Clear();
        }

        var state = _source!.State;
        var (now, code) = (Now(), CalendarSourceProblems.CodeOf(failure?.Kind ?? ProviderErrorKind.Bug));
        var pause = code == ProblemCodes.CredentialsRefused ? AfterRefusal : TimeSpan.FromTicks(Math.Min(LongestPause.Ticks, ServerInterval.Ticks << Math.Min(state.Failures, 8)));
        return SaveAsync(state with
        {
            TriedAt = now, NextAt = now + (failure?.RetryAfter is { } wished && wished > pause ? wished : pause), Failures = state.Failures + 1, Problem = code
        });
    }

    private Task SaveAsync(CalendarSourceStateDto state)
    {
        var before = _source!;
        _source = before with { State = state };
        return save(before, state);
    }

    [LoggerMessage(727, LogLevel.Error, "Reading the calendar source {SourceId} failed unexpectedly.")]
    private partial void LogUnexpected(Exception exception, Guid sourceId);

    private sealed class InnerCache(ICachedObjectView cache) : ICachedObjectView
    {
        /// <summary>Keys the store had when the source was compared with it.</summary>
        public HashSet<string> Known { get; } = new(StringComparer.Ordinal);

        public async IAsyncEnumerable<CachedObjectVersion> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var item in cache.ReadAsync(cancellationToken))
            {
                var inner = item with { Key = CalendarSourceKey.InnerOf(item.Key) };
                Known.Add(inner.Key);
                yield return inner;
            }
        }
    }
}
