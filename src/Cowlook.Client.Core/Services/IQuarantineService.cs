using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What the spam filter has held back for the own mailbox.</summary>
public interface IQuarantineService
{
    event Action? Changed;

    /// <summary>Whether the operator shows it here. Otherwise there is only the page of the mail server.</summary>
    bool IsOffered { get; }

    /// <summary>Null until it was read.</summary>
    IReadOnlyList<QuarantineItem>? Items { get; }

    /// <summary>The last request has failed.</summary>
    bool HasFailed { get; }

    Task LoadAsync();

    /// <returns>Null if it cannot be read.</returns>
    Task<QuarantinePreview?> PreviewAsync(int id);

    /// <summary>Has messages delivered, one after the other.</summary>
    /// <returns>How many are on their way.</returns>
    Task<int> ReleaseAsync(IReadOnlyCollection<int> ids);

    Task DeleteAsync(IReadOnlyCollection<int> ids);
}
