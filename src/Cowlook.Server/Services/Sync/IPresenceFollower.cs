using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Sync;

/// <summary>An engine of its own that works for the same people as the mail engine does, and as long as it does.</summary>
internal interface IPresenceFollower
{
    void NotePresence(PrincipalScope scope);

    /// <summary>Stops the work for an account, because nobody is here or its access has changed.</summary>
    void Drop(AccountScope scope);
}
