using System.Runtime.CompilerServices;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;
using Xunit;

namespace Cowlook.Tests;

/// <summary>When a source of calendars is asked, and what its failures do.</summary>
public sealed class CalendarSourceTests : IDisposable
{
    private static readonly AccountScope Account = new(new(Guid.CreateVersion7()), AccountId.New());
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();
    private readonly FakeServer _server = new();
    private readonly CalendarSourceProtector _protector = new(new EphemeralDataProtectionProvider());
    private readonly CalendarFeedClient _feeds = new(new OutboundGuard([], []));
    private readonly CalendarSource _source;
    private CalendarSourceDto _row;

    public CalendarSourceTests()
    {
        _row = new(Guid.CreateVersion7(), Account, CalendarSourceKind.Server, "Other", "other.example", "ann", Protect("first"), new(null, null, _clock.GetUtcNow()));
        _source = new(_row.Id, new(_server, _feeds, new NoReader(), _protector, null!, null!, _clock), (source, state) =>
        {
            // As the store does: a state that belongs to another password is dropped.
            _row = source.ProtectedAccess.SequenceEqual(_row.ProtectedAccess) ? _row with { State = state } : _row;
            return Task.CompletedTask;
        }, _clock, NullLogger.Instance);
    }

    public void Dispose()
    {
        _source.Dispose();
        _feeds.Dispose();
    }

    [Fact]
    public async Task A_source_is_asked_again_only_when_it_is_time_and_later_after_each_failure()
    {
        Assert.Equal([$"source/{_row.Id}/home/"], (await ListAsync()).Select(calendar => calendar.Key));
        Assert.Null(_row.State.ReadAt);
        await SynchronizeAsync();
        Assert.Equal(_clock.GetUtcNow().ToUnixTimeSeconds(), _row.State.ReadAt?.ToUnixTimeSeconds());
        await ListAsync();
        Assert.Equal(1, _server.Lists);

        _server.Failure = new ProviderException(ProviderErrorKind.Unreachable);
        foreach (var minutes in new[] { 5, 5, 10, 20, 40, 80, 160, 320, 360, 360 })
        {
            _clock.Advance(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
            var before = _server.Lists;
            await ListAsync();
            Assert.Equal(before, _server.Lists);
            _clock.Advance(TimeSpan.FromSeconds(1));
            Assert.Single(await ListAsync());
            Assert.Equal((before + 1, ProblemCodes.ProviderUnreachable), (_server.Lists, _row.State.Problem));
        }

        _server.Failure = null;
        _clock.Advance(TimeSpan.FromHours(6));
        await ListAsync();
        Assert.Equal(ProblemCodes.ProviderUnreachable, _row.State.Problem);
        await SynchronizeAsync();
        Assert.Equal((null, 0), (_row.State.Problem, _row.State.Failures));
    }

    [Fact]
    public async Task A_refused_password_waits_for_a_day_or_for_a_new_one()
    {
        _server.Failure = new ProviderException(ProviderErrorKind.AuthenticationFailed);
        Assert.Empty(await ListAsync());
        Assert.Equal((ProblemCodes.CredentialsRefused, _clock.GetUtcNow().AddDays(1).ToUnixTimeSeconds()), (_row.State.Problem, _row.State.NextAt.ToUnixTimeSeconds()));
        _server.Failure = null;
        _clock.Advance(TimeSpan.FromHours(23));
        Assert.Empty(await ListAsync());
        _row = _row with { ProtectedAccess = Protect("second"), State = _row.State with { NextAt = _clock.GetUtcNow(), Failures = 0, Problem = null } };
        Assert.Single(await ListAsync());
        Assert.Equal("second", _server.LastPassword);
    }

    [Fact]
    public async Task What_an_old_connection_still_says_is_not_held_against_the_new_password()
    {
        await ListAsync();
        await SynchronizeAsync(async () =>
        {
            _row = _row with { ProtectedAccess = Protect("second"), State = _row.State with { NextAt = _clock.GetUtcNow() } };
            await ListAsync();
            _server.Failure = new ProviderException(ProviderErrorKind.AuthenticationFailed);
        });
        Assert.Null(_row.State.Problem);
    }

    [Fact]
    public async Task A_failure_nobody_has_thought_of_stays_with_the_source()
    {
        await ListAsync();
        _server.Failure = new FormatException("What is this?");
        Assert.Empty(await SynchronizeAsync());
        Assert.Equal(ProblemCodes.InternalError, _row.State.Problem);
    }

    [Theory]
    [InlineData(15_000, 0, false)]
    [InlineData(15_000, 5_000, false)]
    [InlineData(15_000, 5_001, true)]
    [InlineData(0, 20_001, true)]
    public async Task Only_what_is_new_counts_towards_the_limit(int changed, int added, bool isRefused)
    {
        await ListAsync();
        _server.Entries = changed + added;
        await SynchronizeAsync(known: changed);
        Assert.Equal(isRefused ? ProblemCodes.LimitExceeded : null, _row.State.Problem);
    }

    private byte[] Protect(string password) => _protector.Protect(new(new("https://other.example/"), "ann", password));

    private Task<IReadOnlyList<RemoteCalendar>> ListAsync() => _source.ListAsync(_row, [], _token);

    /// <param name="meanwhile">Happens after the first step.</param>
    private async Task<List<ObjectBatch>> SynchronizeAsync(Func<Task>? meanwhile = null, int known = 0)
    {
        var result = new List<ObjectBatch>();
        await foreach (var batch in _source.SyncAsync(new($"source/{_row.Id}/home/", null, null, true, new Cache($"source/{_row.Id}", known)), _token))
        {
            result.Add(batch);
            if (meanwhile is not null)
            {
                await meanwhile();
                meanwhile = null;
            }
        }

        return result;
    }

    private sealed class Cache(string prefix, int count) : ICachedObjectView
    {
        public async IAsyncEnumerable<CachedObjectVersion> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            for (var index = 0; index < count; index++)
            {
                yield return new($"{prefix}/home/{index}.ics", "old");
            }
        }
    }

    private sealed class NoReader : ICalendarFeedReader
    {
        public CalendarFeed Read(ReadOnlySpan<byte> content) => throw new NotSupportedException();
    }

    /// <summary>One calendar, whose entries have all changed.</summary>
    private sealed class FakeServer : IExternalCalendarFactory
    {
        public Exception? Failure { get; set; }
        public int Lists { get; set; }
        public int Entries { get; set; } = 1;
        public string? LastPassword { get; private set; }

        public Task<IExternalCalendars> OpenAsync(Uri address, GroupwareCredential credential, CancellationToken cancellationToken)
        {
            LastPassword = credential.Password;
            return Task.FromResult<IExternalCalendars>(new Provider(this));
        }

        private sealed class Provider(FakeServer server) : IExternalCalendars, ICalendarProvider
        {
            ICalendarProvider IExternalCalendars.Provider => this;

            public Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
            {
                server.Lists++;
                return server.Failure is { } failure ? Task.FromException<IReadOnlyList<RemoteCalendar>>(failure) : Task.FromResult<IReadOnlyList<RemoteCalendar>>(
                    [new("/home/", "Home", null, null, "ann", CalendarAccess.Owner, CalendarKind.Own, CalendarContents.Events, CalendarCapabilities.WriteEvents, new(int.MaxValue, null, null), null)]);
            }

            public async IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
            {
                await foreach (var _ in request.Cache.ReadAsync(cancellationToken))
                {
                }

                foreach (var keys in Enumerable.Range(0, server.Entries).Chunk(100))
                {
                    if (server.Failure is { } failure)
                    {
                        throw failure;
                    }

                    yield return new([.. keys.Select(index => new RemoteObject($"/home/{index}.ics", "new", PayloadFormat.ICalendar, ""))], [], null);
                }

                if (server.Failure is { } late)
                {
                    throw late;
                }

                yield return new([], [], new("test", 1, "done"));
            }

            public Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken) => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }
    }
}
