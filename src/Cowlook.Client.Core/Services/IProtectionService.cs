using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The spam filter of the mail server and the protected ways of mail, for the own mailbox.</summary>
public interface IProtectionService
{
    event Action? Changed;

    /// <summary>False if the operator does not offer it.</summary>
    bool IsOffered { get; }

    /// <summary>Null until it was read.</summary>
    MailProtection? Current { get; }

    /// <summary>Why the last request was refused: a code of <see cref="ProblemCodes"/>, or empty if there was no answer. Null if it was not.</summary>
    string? Problem { get; }

    Task LoadAsync();

    Task<bool> ChangeAsync(MailProtectionPatch patch);
}
