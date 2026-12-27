namespace Cowlook.Server.Http;

/// <summary>What an endpoint of the API needs to know about its caller.</summary>
internal enum SessionUse
{
    /// <summary>A session, and the principal the client believes it works for. The default.</summary>
    Principal,

    /// <summary>A session. The client may not know its principal yet.</summary>
    Session,

    /// <summary>Nothing. A session counts if there is one.</summary>
    Optional
}
