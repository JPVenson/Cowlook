using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Tests;

/// <summary>mailcow's administration API in memory, with switches for everything that can go wrong.</summary>
internal sealed class FakeMailcowApi : IMailcowApi
{
    private int _nextId = 100;

    public Dictionary<string, MailcowMailbox> Mailboxes { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<AppPasswordEntry>> Entries { get; } = new(StringComparer.Ordinal);
    public Dictionary<int, string> Passwords { get; } = [];
    public Dictionary<string, List<MailcowAlias>> Aliases { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> AliasDomains { get; } = new(StringComparer.Ordinal);
    public HashSet<string> InactiveDomains { get; } = new(StringComparer.Ordinal);
    public List<string> Calls { get; } = [];

    /// <summary>Runs before every call. Throw here to let it fail.</summary>
    public Action<string> Before { get; set; } = _ => { };

    /// <summary>Runs after a call has taken effect. Throw here to lose the answer.</summary>
    public Action<string> After { get; set; } = _ => { };

    public MailcowMailbox AddMailbox(string address, string? passwordStamp = "2026-01-01 10:00:00") =>
        Mailboxes[address] = new(address, address[(address.IndexOf('@') + 1)..], "Somebody", IsActive: true, IsShared: false,
            MustChangePassword: false, "2025-01-01 10:00:00", passwordStamp, []);

    public List<AppPasswordEntry> EntriesOf(string address) =>
        Entries.TryGetValue(address, out var entries) ? entries : Entries[address] = [];

    public Task<MailcowMailbox?> FindMailboxAsync(string address, CancellationToken cancellationToken) =>
        Answer("find-mailbox", () => Mailboxes.GetValueOrDefault(address));

    public Task<IReadOnlyList<string>> ListMailboxesAsync(CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<string>>("mailboxes", () => [.. Mailboxes.Keys]);

    public Task<bool> IsDomainActiveAsync(string domain, CancellationToken cancellationToken) =>
        Answer("domain", () => !InactiveDomains.Contains(domain));

    public Task CheckWriteAccessAsync(CancellationToken cancellationToken) => Answer("write-access", () => true);

    public Task<PasswordPolicy> GetPasswordPolicyAsync(CancellationToken cancellationToken) => Answer("policy", () => new PasswordPolicy(6));

    public Task AddAppPasswordAsync(string mailbox, string name, string password, CancellationToken cancellationToken) => Answer("add", () =>
    {
        EntriesOf(mailbox).Add(new(++_nextId, name, IsActive: true));
        Passwords[_nextId] = password;
        return true;
    });

    public Task<IReadOnlyList<AppPasswordEntry>> ListAppPasswordsAsync(string mailbox, CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<AppPasswordEntry>>("list", () => [.. EntriesOf(mailbox)]);

    public Task DeleteAppPasswordAsync(int id, CancellationToken cancellationToken) =>
        Answer("delete", () => Entries.Values.Sum(entries => entries.RemoveAll(entry => entry.Id == id)));

    public Task<IReadOnlyList<MailcowAlias>> ListAliasesAsync(string domain, CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<MailcowAlias>>("aliases", () => Aliases.GetValueOrDefault(domain) ?? []);

    public Task<IReadOnlyDictionary<string, string>> ListAliasDomainsAsync(CancellationToken cancellationToken) =>
        Answer<IReadOnlyDictionary<string, string>>("alias-domains", () => AliasDomains);

    public List<MailcowQuarantineItem> Held { get; } = [];

    /// <summary>Holds back the answers to calls about the quarantine. What they say is what was true when they were asked.</summary>
    public Queue<Task> Delays { get; } = [];

    public async Task<IReadOnlyList<MailcowQuarantineItem>> ListQuarantineAsync(CancellationToken cancellationToken)
    {
        MailcowQuarantineItem[] items = [.. Held];
        await (Delays.TryDequeue(out var delay) ? delay : Task.CompletedTask);
        return items;
    }

    public Task<byte[]?> ReadQuarantinedAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

    public async Task ReleaseQuarantinedAsync(int id, CancellationToken cancellationToken)
    {
        await (Delays.TryDequeue(out var delay) ? delay : Task.CompletedTask);
        Held.RemoveAll(item => item.Message.Id == id);
    }

    public Task DeleteQuarantinedAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<TemporaryAddress>> ListTemporaryAddressesAsync(string mailbox, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task AddTemporaryAddressAsync(string mailbox, TemporaryAddressTerm term, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task ChangeTemporaryAddressAsync(string address, TemporaryAddressTerm term, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task DeleteTemporaryAddressAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();

    public List<MailcowSource> Sources { get; } = [];
    public List<MailcowSyncJob> SyncJobs { get; } = [];

    public Task<IReadOnlyList<MailcowSource>> ListSourcesAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<MailcowSource>>("sources", () => [.. Sources]);

    /// <summary>With one of somebody else, which mailcow never does. Nobody should trust it that far.</summary>
    public Task<IReadOnlyList<MailcowSyncJob>> ListSyncJobsAsync(string mailbox, CancellationToken cancellationToken) => Answer<IReadOnlyList<MailcowSyncJob>>("jobs", () => [.. SyncJobs]);

    public Task AddSyncJobAsync(string mailbox, MailFetchRequest request, CancellationToken cancellationToken) => Answer("add-job", () =>
    {
        SyncJobs.Add(new(++_nextId, mailbox, request.SourceId, "Source", request.UserName, true, false, false, false, null, request.IntervalMinutes, request.MaxAgeDays ?? 0, request.Folder ?? ""));
        return true;
    });

    public Task ChangeSyncJobAsync(int id, MailFetchPatch patch, CancellationToken cancellationToken) => Answer("change-job", () =>
    {
        var index = SyncJobs.FindIndex(job => job.Id == id);
        SyncJobs[index] = SyncJobs[index] with { IsActive = patch.IsActive ?? SyncJobs[index].IsActive };
        return true;
    });

    public Task DeleteSyncJobAsync(int id, CancellationToken cancellationToken) => Answer("delete-job", () => SyncJobs.RemoveAll(job => job.Id == id));

    public List<MailcowResource> Resources { get; } = [];

    public Task<IReadOnlyList<MailcowResource>> ListResourcesAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<MailcowResource>>("resources", () => [.. Resources]);

    /// <summary>What counts for everybody.</summary>
    public (double Junk, double Refuse) UsualScore { get; set; } = (8, 15);
    public Dictionary<string, (double Junk, double Refuse)> Scores { get; } = new(StringComparer.Ordinal);
    public List<MailcowListedSender> Senders { get; } = [];
    public MailcowTransport Transport { get; set; } = new("hourly", "reject", false, false);

    public Task<(double Junk, double Refuse)> GetSpamScoreAsync(string? mailbox, CancellationToken cancellationToken) =>
        Answer("score", () => mailbox is not null && Scores.TryGetValue(mailbox, out var score) ? score : UsualScore);

    public Task SetSpamScoreAsync(string mailbox, (double Junk, double Refuse)? score, CancellationToken cancellationToken) => Answer("set-score", () =>
    {
        Scores.Remove(mailbox);
        return score is { } wanted && Scores.TryAdd(mailbox, wanted);
    });

    public Task<IReadOnlyList<MailcowListedSender>> ListSendersAsync(string mailbox, CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<MailcowListedSender>>("senders", () => [.. Senders.Where(sender => sender.Owner == mailbox || sender.Owner == mailbox[(mailbox.IndexOf('@') + 1)..])]);

    public Task AddSenderAsync(string mailbox, string pattern, bool isTrusted, CancellationToken cancellationToken) => Answer("add-sender", () =>
    {
        Senders.Add(new(++_nextId, mailbox, pattern, isTrusted));
        return true;
    });

    public Task DeleteSenderAsync(int id, CancellationToken cancellationToken) => Answer("delete-sender", () => Senders.RemoveAll(sender => sender.Id == id));

    public Task<MailcowTransport?> FindTransportAsync(string mailbox, CancellationToken cancellationToken) => Answer("transport", () => Mailboxes.ContainsKey(mailbox) ? Transport : null);

    public Task SetQuarantineMailAsync(string mailbox, string often, CancellationToken cancellationToken) => Answer("set-notices", () => Transport = Transport with { QuarantineMail = often });

    public Task SetQuarantineKindsAsync(string mailbox, string kinds, CancellationToken cancellationToken) => Answer("set-kinds", () => Transport = Transport with { QuarantineKinds = kinds });

    public Task SetEncryptedWaysAsync(string mailbox, bool? arrival, bool? sending, CancellationToken cancellationToken) =>
        Answer("set-ways", () => Transport = Transport with { EncryptedArrival = arrival ?? Transport.EncryptedArrival, EncryptedSending = sending ?? Transport.EncryptedSending });

    private Task<T> Answer<T>(string call, Func<T> work)
    {
        Calls.Add(call);
        try
        {
            Before(call);
            var result = work();
            After(call);
            return Task.FromResult(result);
        }
        catch (Exception exception)
        {
            return Task.FromException<T>(exception);
        }
    }
}
