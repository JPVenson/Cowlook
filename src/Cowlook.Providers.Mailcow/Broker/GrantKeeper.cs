using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Providers.Mailcow.Api;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// Creates, checks and removes app passwords at mailcow. Every step is on disk before the next one, so a crash at any
/// point leaves nothing that is not cleaned up.
/// </summary>
internal sealed partial class GrantKeeper(
    IMailcowApi api, SignInGate gate, GrantList grants, MailcowOptions mailcow, TimeProvider clock, ILogger<GrantKeeper> logger) : IDisposable
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(31);

    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan CheckRetry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ShortestCheckInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MissingTolerance = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan[] RemovalRetries =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)];

    private static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Passwords just created, for a second browser of the same person that signs in before the server has stored the first
    /// answer. Without this, each of the two would take the other's app password away.
    /// </summary>
    private readonly ConcurrentDictionary<string, (string Password, DateTimeOffset Until)> _fresh = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _mailboxLocks = new(StringComparer.Ordinal);
    private readonly string _label = $"{mailcow.AppPasswordName} ";

    /// <summary>How the last contact with mailcow went.</summary>
    public string MailcowState { get; private set; } = "ok";

    /// <summary>Nobody has the password of an entry that was being created when the process ended.</summary>
    public void RecoverAfterStart()
    {
        foreach (var grant in grants.All.Where(grant => grant.State == GrantState.Creating))
        {
            grants.Put(grant with { State = GrantState.Removing, NextAttemptAt = clock.GetUtcNow() });
        }
    }

    /// <summary>Gives a mailbox whose owner has just signed in its app password.</summary>
    /// <exception cref="SignInRefusedException">The gate refuses, or mailcow does not answer.</exception>
    public async Task<BrokerSignIn> SignInAsync(string? address, string? displayName, IReadOnlySet<string> held, CancellationToken cancellationToken)
    {
        using var _ = await LockAsync(address ?? "", cancellationToken);
        var mailbox = await gate.RequireAsync(address, cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var grant in grants.All.Where(grant => grant.Mailbox == mailbox.Address
            && grant.State is GrantState.Current or GrantState.Suspended))
        {
            var checkedGrant = await CheckAsync(grant, mailbox, cancellationToken);
            if (checkedGrant is { State: GrantState.Suspended })
            {
                throw new SignInRefusedException(SignInReasons.AccessDisabled);
            }

            if (checkedGrant is { State: GrantState.Current })
            {
                var isHeld = held.Contains(grant.Id);
                var isFresh = _fresh.TryGetValue(grant.Id, out var fresh) && now < fresh.Until;
                if (isHeld || isFresh)
                {
                    grants.Put(checkedGrant with { LastSignInAt = now, MissingSince = null });
                    return new(mailbox.Address, displayName, mailbox.CreatedAt, grant.Id, isHeld ? null : fresh.Password);
                }

                // The server has lost the password, so this entry is of no use to anybody.
                BeginRemoval(checkedGrant, endReason: null);
            }
        }

        var created = await CreateAsync(mailbox, now, cancellationToken);
        return new(mailbox.Address, displayName, mailbox.CreatedAt, created.Grant.Id, created.Password);
    }

    /// <returns>Which of the held grants are over, with the reason.</returns>
    public IReadOnlyList<EndedGrant> Sync(IReadOnlySet<string> held)
    {
        var now = clock.GetUtcNow();
        foreach (var id in _fresh.Where(entry => held.Contains(entry.Key) || now >= entry.Value.Until).Select(entry => entry.Key).ToArray())
        {
            _fresh.TryRemove(id, out var _);
        }

        var ended = held.Select(id => grants.Find(id) is { } grant
                ? grant.EndReason is { } reason ? new EndedGrant(id, reason) : null
                : new EndedGrant(id, GrantEndReasons.Unknown))
            .OfType<EndedGrant>().ToArray();
        foreach (var grant in grants.All.Where(grant => !held.Contains(grant.Id)))
        {
            switch (grant.State)
            {
                case GrantState.Ended:
                    grants.Remove(grant.Id);
                    break;
                case GrantState.Current when grant.MissingSince is null:
                    grants.Put(grant with { MissingSince = now });
                    break;
                case GrantState.Current when now - grant.MissingSince >= MissingTolerance:
                    LogMissing(grant.Id);
                    BeginRemoval(grant, endReason: null);
                    break;
            }
        }

        foreach (var grant in grants.All.Where(grant => grant.MissingSince is not null && held.Contains(grant.Id)))
        {
            grants.Put(grant with { MissingSince = null });
        }

        return ended;
    }

    /// <summary>Looks at mailcow whether the grant is still in order. Within a minute the last result is repeated.</summary>
    public async Task<GrantCheck> CheckAsync(string grantId, CancellationToken cancellationToken)
    {
        if (grants.Find(grantId) is not { } grant)
        {
            return new(false, GrantEndReasons.Unknown);
        }

        if (grant.State != GrantState.Current)
        {
            return new(false, grant.EndReason ?? GrantEndReasons.Unknown);
        }

        if (grant.CheckedAt is { } last && clock.GetUtcNow() - last < ShortestCheckInterval)
        {
            return new(true, null);
        }

        using var _ = await LockAsync(grant.Mailbox, cancellationToken);
        try
        {
            var mailbox = await gate.FindUsableAsync(grant.Mailbox, cancellationToken);
            var result = await CheckAsync(grants.Find(grantId) ?? grant, mailbox, cancellationToken);
            MailcowState = "ok";
            return result is { State: GrantState.Current } ? new(true, null) : new(false, result?.EndReason ?? GrantEndReasons.Unknown);
        }
        catch (Exception exception) when (NoteFailure(exception))
        {
            return new(null, null);
        }
    }

    public void Release(string grantId)
    {
        if (grants.Find(grantId) is { State: GrantState.Current or GrantState.Creating } grant)
        {
            BeginRemoval(grant, endReason: null);
        }
    }

    /// <summary>Does what is due: removals, hourly checks and the limit of 31 days.</summary>
    public async Task WorkAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var grant in grants.All)
        {
            switch (grant.State)
            {
                case GrantState.Current when now - grant.LastSignInAt >= Lifetime:
                    BeginRemoval(grant, GrantEndReasons.Expired);
                    break;
                case GrantState.Current or GrantState.Suspended when now >= (grant.NextAttemptAt ?? (grant.CheckedAt ?? grant.LastSignInAt) + CheckInterval):
                    if ((await CheckAsync(grant.Id, cancellationToken)).IsInOrder is null && grants.Find(grant.Id) is { } unchecked_)
                    {
                        grants.Put(unchecked_ with { NextAttemptAt = now + CheckRetry });
                    }

                    break;
            }
        }

        foreach (var grant in grants.All.Where(grant => grant.State == GrantState.Removing && now >= (grant.NextAttemptAt ?? now)))
        {
            await RemoveAsync(grant, cancellationToken);
        }
    }

    /// <summary>Whether an entry at mailcow was made by this installation.</summary>
    public bool IsOwn(string name) => name.StartsWith(_label, StringComparison.Ordinal) && NoncePattern().IsMatch(name[_label.Length..]);

    /// <summary>One thing at a time for each mailbox.</summary>
    public async Task<IDisposable> LockAsync(string mailbox, CancellationToken cancellationToken)
    {
        var gateLock = _mailboxLocks.GetOrAdd(mailbox, _ => new(1, 1));
        await gateLock.WaitAsync(cancellationToken);
        return new Releaser(gateLock);
    }

    /// <summary>The operator took the entry of a grant away. The server learns it if it still holds the grant.</summary>
    public void NoteRemoved(Grant grant)
    {
        _fresh.TryRemove(grant.Id, out var _);
        if (grant is { State: GrantState.Removing, EndReason: null })
        {
            grants.Remove(grant.Id);
            return;
        }

        LogEnded(grant.Id, GrantEndReasons.CredentialRemoved);
        grants.Put(grant with { State = GrantState.Ended, EndReason = grant.EndReason ?? GrantEndReasons.CredentialRemoved });
    }

    public void Dispose()
    {
        foreach (var gateLock in _mailboxLocks.Values)
        {
            gateLock.Dispose();
        }
    }

    /// <returns>The grant as it is now, or null if its entry is gone and nobody has to be told.</returns>
    private async Task<Grant?> CheckAsync(Grant grant, MailcowMailbox? mailbox, CancellationToken cancellationToken)
    {
        if (mailbox is null || mailbox.CreatedAt != grant.MailboxCreatedAt)
        {
            return BeginRemoval(grant, GrantEndReasons.MailboxUnavailable);
        }

        if (mailbox.PasswordStamp != grant.PasswordStamp)
        {
            return BeginRemoval(grant, GrantEndReasons.PasswordChanged);
        }

        var entry = (await api.ListAppPasswordsAsync(grant.Mailbox, cancellationToken))
            .FirstOrDefault(entry => entry.Id == grant.EntryId && entry.Name == grant.EntryName);
        var now = clock.GetUtcNow();
        if (entry is null)
        {
            LogEnded(grant.Id, GrantEndReasons.CredentialRemoved);
            return grants.Put(grant with { State = GrantState.Ended, EndReason = GrantEndReasons.CredentialRemoved });
        }

        if (!entry.IsActive)
        {
            return grants.Put(grant with
            {
                State = GrantState.Suspended, EndReason = GrantEndReasons.CredentialDisabled, CheckedAt = now, NextAttemptAt = null
            });
        }

        return grant.State == GrantState.Suspended
            ? BeginRemoval(grant, GrantEndReasons.CredentialDisabled) // switched on again, but its password is gone
            : grants.Put(grant with { CheckedAt = now, NextAttemptAt = null });
    }

    private async Task<(Grant Grant, string Password)> CreateAsync(MailcowMailbox mailbox, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var policy = await api.GetPasswordPolicyAsync(cancellationToken);
        var nonce = RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz0123456789", 12);
        var grant = grants.Put(new(Guid.CreateVersion7().ToString("N"), mailbox.Address, _label + nonce, GrantState.Creating,
            mailbox.CreatedAt, mailbox.PasswordStamp, LastSignInAt: now));
        try
        {
            // One character of every class for the policy, the rest is what makes it safe.
            var password = RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", Math.Max(43, policy.MinLength)) + "aA1-";
            await api.AddAppPasswordAsync(mailbox.Address, grant.EntryName, password, cancellationToken);
            var entries = await api.ListAppPasswordsAsync(mailbox.Address, cancellationToken);
            var entry = entries.SingleOrDefault(entry => entry.Name == grant.EntryName)
                ?? throw new MailcowUnavailableException("mailcow does not list the app password it has just added.");
            grant = grants.Put(grant with { State = GrantState.Current, EntryId = entry.Id, CheckedAt = now });
            _fresh[grant.Id] = (password, now + FreshFor);
            LogCreated(grant.Id);
            await RemoveLeftoversAsync(mailbox.Address, entries, cancellationToken);
            return (grant, password);
        }
        catch when (grants.Find(grant.Id) is { State: GrantState.Creating } unfinished)
        {
            BeginRemoval(unfinished, endReason: null);
            throw;
        }
    }

    /// <summary>Entries of this installation that no grant names stem from a lost list. An entry its owner switched off stays.</summary>
    private async Task RemoveLeftoversAsync(string mailbox, IReadOnlyList<AppPasswordEntry> entries, CancellationToken cancellationToken)
    {
        var known = grants.All.Select(grant => grant.EntryName).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in entries.Where(entry => entry.IsActive && IsOwn(entry.Name) && !known.Contains(entry.Name)))
        {
            try
            {
                await api.DeleteAppPasswordAsync(entry.Id, cancellationToken);
                LogLeftover(mailbox.Length);
            }
            catch (MailcowUnavailableException exception)
            {
                // The next sign-in tries again.
                LogFailure(exception);
            }
        }
    }

    private async Task RemoveAsync(Grant grant, CancellationToken cancellationToken)
    {
        using var _ = await LockAsync(grant.Mailbox, cancellationToken);
        try
        {
            // The id alone could belong to somebody else by now, so it has to be listed for this mailbox with this name.
            var entry = (await api.ListAppPasswordsAsync(grant.Mailbox, cancellationToken)).FirstOrDefault(entry => entry.Name == grant.EntryName);
            if (entry is not null)
            {
                await api.DeleteAppPasswordAsync(entry.Id, cancellationToken);
            }

            MailcowState = "ok";
            LogRemoved(grant.Id);
            if (grant.EndReason is null)
            {
                grants.Remove(grant.Id);
            }
            else
            {
                grants.Put(grant with { State = GrantState.Ended });
            }
        }
        catch (Exception exception) when (NoteFailure(exception))
        {
            var wait = RemovalRetries[Math.Min(grant.Attempts, RemovalRetries.Length - 1)];
            grants.Put(grant with { Attempts = grant.Attempts + 1, NextAttemptAt = clock.GetUtcNow() + wait });
        }
    }

    private Grant BeginRemoval(Grant grant, string? endReason)
    {
        if (endReason is not null)
        {
            LogEnded(grant.Id, endReason);
        }

        return grants.Put(grant with
        {
            State = GrantState.Removing, EndReason = endReason ?? grant.EndReason, NextAttemptAt = clock.GetUtcNow(), Attempts = 0
        });
    }

    private bool NoteFailure(Exception exception)
    {
        if (exception is not (MailcowUnavailableException or MailcowRefusedException))
        {
            return false;
        }

        MailcowState = exception is MailcowRefusedException ? "keyRefused" : "unreachable";
        LogFailure(exception);
        return true;
    }

    [GeneratedRegex("^[a-z0-9]{12}$")]
    private static partial Regex NoncePattern();

    [LoggerMessage(600, LogLevel.Information, "Grant {GrantId} created.")]
    private partial void LogCreated(string grantId);

    [LoggerMessage(601, LogLevel.Information, "Grant {GrantId} removed at mailcow.")]
    private partial void LogRemoved(string grantId);

    [LoggerMessage(602, LogLevel.Information, "Grant {GrantId} ended: {Reason}.", EventName = "GrantEnded")]
    private partial void LogEnded(string grantId, string reason);

    [LoggerMessage(603, LogLevel.Warning, "Grant {GrantId} is no longer held by the server.")]
    private partial void LogMissing(string grantId);

    [LoggerMessage(604, LogLevel.Information, "An app password of a lost list was removed from a mailbox whose name has {Length} characters.")]
    private partial void LogLeftover(int length);

    [LoggerMessage(605, LogLevel.Warning, "mailcow did not do what was asked.", EventName = "MailcowApiUnavailable")]
    private partial void LogFailure(Exception exception);

    private sealed class Releaser(SemaphoreSlim gateLock) : IDisposable
    {
        public void Dispose() => gateLock.Release();
    }
}
