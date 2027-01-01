using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Start and end of the application in this tab.</summary>
public interface ISessionService
{
    string DisplayName { get; }
    string MailboxAddress { get; }

    /// <summary>Pages of the mail server for what cowlook leaves to it.</summary>
    AccountLinks Links { get; }

    /// <summary>Who is signed in, or null until the first screen can be shown.</summary>
    Guid? PersonId { get; }

    /// <summary>What this installation calls itself, where its help is, and the languages it offers.</summary>
    UiInfo Ui { get; }

    /// <summary>Whether the first screen can be shown.</summary>
    bool IsReady { get; }
    bool HasLoadError { get; }
    bool HasSignOutError { get; }

    /// <summary>Loads everything for the first screen. Call it again after an error.</summary>
    Task LoadAsync();

    /// <summary>Every browser the person is signed in with, this one first, or null if the list cannot be had.</summary>
    Task<IReadOnlyList<SessionEntry>?> ListSessionsAsync();

    /// <summary>Signs out another browser.</summary>
    /// <returns>Whether nobody is signed in there any more.</returns>
    Task<bool> EndSessionAsync(Guid sessionId);

    /// <param name="everywhere">In every browser, and without leaving anything that works in the background.</param>
    Task SignOutAsync(bool everywhere = false);
}
