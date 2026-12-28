using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Identities, signatures, and whom somebody writes to.</summary>
public interface ISenderService
{
    event Action? Changed;

    SenderOptions Options { get; }

    /// <summary>False until the first answer, and nobody can change anything before.</summary>
    bool IsLoaded { get; }

    bool HasWriteError { get; }

    /// <summary>Why the last change was refused, a code of <see cref="ProblemCodes"/>, or null.</summary>
    string? Problem { get; }

    /// <summary>Reads the options unless they are here already.</summary>
    Task LoadAsync();

    Task ReloadAsync();

    /// <summary>Whether an address needs no question to the mail server.</summary>
    bool IsKnown(string address);

    /// <summary>The identity for an address, or null for a typed one.</summary>
    Identity? Find(string address);

    /// <summary>What applies to messages from an address: the sender with this address or the closest pattern, or null.</summary>
    Identity? FindProfile(string address);

    /// <summary>The signature for a message from an address, or null.</summary>
    string? FindSignature(string address, bool isReply);

    Task<SenderVerdict> CheckAsync(Guid accountId, string address, bool isAgain = false);

    Task<PeopleList> FindPeopleAsync(string text, CancellationToken cancellationToken);

    Task ForgetPersonAsync(string address);

    Task<bool> PutIdentityAsync(IdentityRequest identity);

    Task<bool> DeleteIdentityAsync(Guid id);

    Task<bool> PutSignatureAsync(SignatureRequest signature);

    Task<bool> DeleteSignatureAsync(Guid id);
}
