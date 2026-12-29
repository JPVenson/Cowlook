using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Keys;

/// <summary>The session a request belongs to. Work nobody waits for has none, and so no unlocked key either.</summary>
internal sealed class CurrentSession
{
    public SessionId? Id { get; private set; }

    public void Bind(SessionId id) => Id = id;
}
