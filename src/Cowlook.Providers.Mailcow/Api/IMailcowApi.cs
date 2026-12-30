using Cowlook.Contracts;
using Cowlook.Core.Broker;

namespace Cowlook.Providers.Mailcow.Api;

/// <summary>
/// The complete list of what the broker does with mailcow's administration key (plan/00-r1-core, section 3.6). There is
/// deliberately no call for an arbitrary route.
/// </summary>
/// <exception cref="MailcowUnavailableException">mailcow did not answer.</exception>
/// <exception cref="MailcowRefusedException">mailcow does not accept the key.</exception>
internal interface IMailcowApi
{
    Task<MailcowMailbox?> FindMailboxAsync(string address, CancellationToken cancellationToken);

    /// <summary>The address of every mailbox. Only for the operator's sweep.</summary>
    Task<IReadOnlyList<string>> ListMailboxesAsync(CancellationToken cancellationToken);

    Task<bool> IsDomainActiveAsync(string domain, CancellationToken cancellationToken);

    /// <summary>Has nothing deleted. Only a key that may change things is allowed to ask for it.</summary>
    Task CheckWriteAccessAsync(CancellationToken cancellationToken);

    Task<PasswordPolicy> GetPasswordPolicyAsync(CancellationToken cancellationToken);

    Task AddAppPasswordAsync(string mailbox, string name, string password, CancellationToken cancellationToken);

    Task<IReadOnlyList<AppPasswordEntry>> ListAppPasswordsAsync(string mailbox, CancellationToken cancellationToken);

    /// <summary>mailcow does not check to whom the id belongs. Only delete what was just listed for the mailbox.</summary>
    Task DeleteAppPasswordAsync(int id, CancellationToken cancellationToken);

    /// <summary>What was held back for everybody, without the messages themselves.</summary>
    Task<IReadOnlyList<MailcowQuarantineItem>> ListQuarantineAsync(CancellationToken cancellationToken);

    /// <summary>mailcow does not check to whom the id belongs. Only ask for what was just listed for the mailbox.</summary>
    /// <returns>The message as it came in, or null if it is too large or gone.</returns>
    Task<byte[]?> ReadQuarantinedAsync(int id, CancellationToken cancellationToken);

    /// <inheritdoc cref="ReadQuarantinedAsync"/>
    Task ReleaseQuarantinedAsync(int id, CancellationToken cancellationToken);

    /// <inheritdoc cref="ReadQuarantinedAsync"/>
    Task DeleteQuarantinedAsync(int id, CancellationToken cancellationToken);

    /// <summary>The temporary addresses of a mailbox that have not ended.</summary>
    Task<IReadOnlyList<TemporaryAddress>> ListTemporaryAddressesAsync(string mailbox, CancellationToken cancellationToken);

    /// <summary>mailcow chooses the address, in the domain of the mailbox, and does not say which.</summary>
    Task AddTemporaryAddressAsync(string mailbox, TemporaryAddressTerm term, CancellationToken cancellationToken);

    /// <summary>mailcow does not check to whom the address belongs. Only change what was just listed for the mailbox.</summary>
    Task ChangeTemporaryAddressAsync(string address, TemporaryAddressTerm term, CancellationToken cancellationToken);

    /// <inheritdoc cref="ChangeTemporaryAddressAsync"/>
    Task DeleteTemporaryAddressAsync(string address, CancellationToken cancellationToken);

    /// <summary>The active servers mail can be fetched from, of all domains and people. Empty for a mailcow that has none of that yet.</summary>
    Task<IReadOnlyList<MailcowSource>> ListSourcesAsync(CancellationToken cancellationToken);

    /// <summary>What is fetched for a mailbox, without passwords.</summary>
    Task<IReadOnlyList<MailcowSyncJob>> ListSyncJobsAsync(string mailbox, CancellationToken cancellationToken);

    /// <summary>Nothing is ever deleted at the other server.</summary>
    Task AddSyncJobAsync(string mailbox, MailFetchRequest request, CancellationToken cancellationToken);

    /// <summary>mailcow does not check to whom the job belongs. Only change what was just listed for the mailbox.</summary>
    Task ChangeSyncJobAsync(int id, MailFetchPatch patch, CancellationToken cancellationToken);

    /// <inheritdoc cref="ChangeSyncJobAsync"/>
    Task DeleteSyncJobAsync(int id, CancellationToken cancellationToken);

    /// <summary>The active rooms and things of all domains.</summary>
    Task<IReadOnlyList<MailcowResource>> ListResourcesAsync(CancellationToken cancellationToken);

    /// <summary>From how many points a message is junk, and from how many it is refused.</summary>
    /// <param name="mailbox">Null for what counts where nobody has chosen anything.</param>
    Task<(double Junk, double Refuse)> GetSpamScoreAsync(string? mailbox, CancellationToken cancellationToken);

    /// <param name="score">Null for what counts for everybody.</param>
    Task SetSpamScoreAsync(string mailbox, (double Junk, double Refuse)? score, CancellationToken cancellationToken);

    /// <summary>The senders a mailbox or its domain has listed.</summary>
    Task<IReadOnlyList<MailcowListedSender>> ListSendersAsync(string mailbox, CancellationToken cancellationToken);

    Task AddSenderAsync(string mailbox, string pattern, bool isTrusted, CancellationToken cancellationToken);

    /// <summary>mailcow does not check to whom the entry belongs. Only delete what was just listed for the mailbox.</summary>
    Task DeleteSenderAsync(int id, CancellationToken cancellationToken);

    /// <returns>Null if there is no such mailbox.</returns>
    Task<MailcowTransport?> FindTransportAsync(string mailbox, CancellationToken cancellationToken);

    Task SetQuarantineMailAsync(string mailbox, string often, CancellationToken cancellationToken);

    Task SetQuarantineKindsAsync(string mailbox, string kinds, CancellationToken cancellationToken);

    /// <summary>What is null stays as it is.</summary>
    Task SetEncryptedWaysAsync(string mailbox, bool? arrival, bool? sending, CancellationToken cancellationToken);

    Task<IReadOnlyList<MailcowAlias>> ListAliasesAsync(string domain, CancellationToken cancellationToken);

    /// <summary>Alias domains by name, each with the domain it stands for.</summary>
    Task<IReadOnlyDictionary<string, string>> ListAliasDomainsAsync(CancellationToken cancellationToken);
}
