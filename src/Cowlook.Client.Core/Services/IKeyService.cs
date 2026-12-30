using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Keys for signed and encrypted mail. A passphrase goes to the server for one request and is kept nowhere here.</summary>
public interface IKeyService
{
    event Action? Changed;

    IReadOnlyList<KeyInfo> Items { get; }

    /// <summary>False until the first answer.</summary>
    bool IsLoaded { get; }

    /// <summary>Why the last change was refused: a code of <see cref="ProblemCodes"/>, or empty if there was no answer. Null if it was not.</summary>
    string? Problem { get; }

    Task LoadAsync();

    /// <summary>Adds an own key from a file.</summary>
    Task<bool> ImportOwnAsync(byte[] file, string password, string passphrase);

    /// <summary>Adds public keys of other people.</summary>
    Task<bool> ImportOthersAsync(byte[] file);

    Task<bool> CreateAsync(string name, string address, string passphrase);

    /// <summary>Opens an own key for this session. Messages that wait for it are read again.</summary>
    Task<bool> UnlockAsync(Guid id, string passphrase);

    Task<bool> LockAsync(Guid id);

    Task<bool> ConfirmAsync(Guid id, bool isConfirmed);

    /// <summary>Lets everybody find an own key by the addresses of the person, or no longer.</summary>
    Task<bool> PublishAsync(Guid id, bool isPublished);

    Task<bool> DeleteAsync(Guid id);

    /// <summary>Adds the keys a message brings along for its sender.</summary>
    Task<bool> AddFromMessageAsync(Guid messageId);

    /// <summary>Asks the domain of an address for its key.</summary>
    Task<bool> LookUpAsync(string address);

    /// <returns>Whether a message could be signed and encrypted, or null if nobody answers.</returns>
    Task<KeyCheck?> CheckAsync(string from, IReadOnlyList<string> recipients);

    /// <returns>The public half, which anybody may have, or null.</returns>
    Task<KeyFile?> ExportPublicAsync(Guid id);

    /// <returns>The key under its passphrase, or null.</returns>
    Task<KeyFile?> ExportAsync(Guid id, string passphrase);
}
