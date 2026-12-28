using System.Data.Common;
using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Operations;

/// <summary>Collects what works and what does not. It asks everybody else and decides nothing.</summary>
internal sealed class StatusReader(
    IServiceScopeFactory scopes, IEnumerable<IMailServerProbe> mailServer, IMailboxEngine engine, ConnectionBudget connections, GrantSynchronizer grants, StorageGuard storage, MessageCache cache,
    RetentionJob retention, BackupInspector backups, ChangeHub hub, BackEndOptions backEnd, VersionCheck versions, ProtocolTrace traces, TimeProvider clock)
{
    private static readonly TimeSpan LateSend = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan OldBackup = TimeSpan.FromHours(36);
    private static readonly TimeSpan LateCleanUp = TimeSpan.FromHours(3);
    private static readonly TimeSpan RecentWait = TimeSpan.FromMinutes(15);

    private readonly DateTimeOffset _startedAt = clock.GetUtcNow();

    /// <param name="isThorough">Also knocks at the mail server and counts the cache. For somebody who waits for the answer.</param>
    public async Task<SystemStatus> ReadAsync(bool isThorough, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var activities = engine.ListActivities();
        var failing = activities.Count(activity => activity.Connection != "active");
        var backup = backups.FindNewest();
        StoreNumbersDto? store = null;
        var checks = new List<SystemCheck>();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            store = await scope.ServiceProvider.GetRequiredService<IOperatorRepository>().CountAsync(now, cancellationToken);
            checks.Add(new("database", SystemCheck.Ok, $"schema {store.Schema}, {store.DatabaseBytes >> 20} MiB"));
        }
        catch (Exception exception) when (exception is DbException or TimeoutException or InvalidOperationException { InnerException: DbException })
        {
            checks.Add(new("database", SystemCheck.Failed, exception.Message));
        }

        checks.AddRange(isThorough
            ? (await Task.WhenAll(mailServer.Select(probe => probe.ProbeAsync(cancellationToken)))).SelectMany(probes => probes).Select(probe =>
                new SystemCheck($"mail server, {probe.Service}", probe.Problem is null ? SystemCheck.Ok : SystemCheck.Failed, probe.Problem is null ? probe.Endpoint : $"{probe.Endpoint}: {probe.Problem}"))
            : []);
        checks.Add(CheckAccounts(activities.Count, failing, now));
        checks.Add(CheckBroker());
        checks.Add(CheckStorage());
        checks.Add(store?.OldestDueSend is { } due && now - due > LateSend
            ? new("sending", SystemCheck.Degraded, $"a message has been due since {due:u}")
            : new("sending", SystemCheck.Ok, store is null ? "unknown without the database" : $"{store.WaitingSends} waiting, {store.UndecidedSends} with an unknown fate"));
        checks.Add(now - (retention.LastSuccess ?? _startedAt) > LateCleanUp
            ? new("clean-up", SystemCheck.Degraded, $"has not succeeded since {retention.LastSuccess ?? _startedAt:u}")
            : new("clean-up", SystemCheck.Ok, retention.LastSuccess is { } success ? $"last at {success:u}" : "waits for its first turn"));
        checks.Add(CheckBackup(backup, now));
        checks.Add(versions.Describe());
        checks.AddRange(traces.End is { } end && now < end ? [new SystemCheck("protocol trace", SystemCheck.Notice, $"is written until {end:u}")] : []);

        var numbers = store is null ? null : new SystemNumbers(store.Principals, store.Sessions, store.Grants, hub.CountStreams(), activities.Count, failing,
            connections.Used, connections.Limit,            store.WaitingSends, store.UndecidedSends, store.DatabaseBytes, isThorough ? cache.CountBytes() : null, storage.FreeBytes,
            backup is { } time ? Math.Round((now - time).TotalHours, 1) : null);
        return new(checks.All(check => check.IsHealthy) ? SystemStatus.Ok : SystemStatus.Degraded, BuildInfo.Id, _startedAt, checks, numbers);
    }

    private SystemCheck CheckAccounts(int connected, int failing, DateTimeOffset now) => failing != 0 && failing == connected
        ? new("mailboxes", SystemCheck.Degraded, $"none of the {connected} that are in use can connect")
        : now - connections.LastWait < RecentWait
            ? new("mailboxes", SystemCheck.Notice, $"{connected} in use, {failing} of them cannot connect. All {connections.Limit} connections were taken, so new mail shows later for some (Imap:MaxConnections)")
            : new("mailboxes", SystemCheck.Ok, $"{connected} in use, {failing} of them cannot connect, {connections.Used} of {connections.Limit} connections");

    private SystemCheck CheckBroker() => !backEnd.IsMailcow
        ? new("broker", SystemCheck.Off, "there is none without mailcow")
        : grants.State switch
        {
            "ok" => new("broker", SystemCheck.Ok, "answers, and mailcow answers it"),
            "brokerUnavailable" => new("broker", SystemCheck.Failed, "does not answer, so nobody can sign in"),
            "unreachable" => new("broker", SystemCheck.Degraded, "answers, but mailcow does not answer it"),
            "keyRefused" => new("broker", SystemCheck.Failed, "mailcow refuses the API key or the address it comes from"),
            "clientRefused" => new("broker", SystemCheck.Failed, "mailcow refuses the OAuth2 client"),
            var other => new("broker", SystemCheck.Degraded, other)
        };

    private SystemCheck CheckStorage()
    {
        var level = storage.Check();
        var free = $"{storage.FreeBytes >> 20} MiB free, {storage.MinFreeSpace >> 20} MiB wanted";
        return level switch
        {
            StorageLevel.Normal => new("disk", SystemCheck.Ok, free),
            StorageLevel.Low => new("disk", SystemCheck.Degraded, $"{free}: nothing is cached"),
            _ => new("disk", SystemCheck.Failed, $"{free}: nothing is cached, and no uploads are accepted")
        };
    }

    private SystemCheck CheckBackup(DateTimeOffset? newest, DateTimeOffset now) => !backups.IsSetUp
        ? new("backup", SystemCheck.Off, "no directory for backups that the server can see")
        : newest is not { } time ? new("backup", SystemCheck.Degraded, "there is no complete set")
        : new("backup", now - time > OldBackup ? SystemCheck.Degraded : SystemCheck.Ok, $"the newest set is from {time:u}");
}
