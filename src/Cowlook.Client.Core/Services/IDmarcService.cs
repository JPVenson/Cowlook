using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What others report about mail in the name of a domain, as far as the reports arrive in one mailbox.</summary>
public interface IDmarcService
{
    event Action? Changed;

    /// <summary>Null until it was read. It stays while another period or domain is read.</summary>
    DmarcOverview? Current { get; }

    bool IsLoading { get; }

    /// <summary>Why the last request was refused: a code of <see cref="ProblemCodes"/>, or empty if there was no answer. Null if it was not.</summary>
    string? Problem { get; }

    /// <param name="domain">Null for the one with most mail.</param>
    Task LoadAsync(Guid accountId, string? domain, int days);

    Task<bool> SetUpAsync(Guid accountId, DmarcSetupRequest request);

    /// <summary>Forgets the numbers. The messages stay.</summary>
    Task<bool> EndAsync(Guid accountId);
}
