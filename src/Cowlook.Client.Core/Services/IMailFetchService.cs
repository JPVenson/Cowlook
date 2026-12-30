using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Mail the mail server fetches for the own mailbox from somewhere else.</summary>
public interface IMailFetchService
{
    event Action? Changed;

    /// <summary>The administrator has set something up, or mail is fetched already. False until that is known.</summary>
    bool IsOffered { get; }

    /// <summary>Null until it was read.</summary>
    MailFetchList? Current { get; }

    /// <summary>Why the last request was refused: a code of <see cref="ProblemCodes"/>, or empty if there was no answer. Null if it was not.</summary>
    string? Problem { get; }

    Task LoadAsync();

    Task<bool> AddAsync(MailFetchRequest request);

    Task<bool> ChangeAsync(int id, MailFetchPatch patch);

    Task<bool> DeleteAsync(int id);
}
