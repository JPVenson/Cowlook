namespace Cowlook.Core.Sessions;

/// <summary>Why a session ended. The values are reason codes of the unified API.</summary>
public static class SessionEndReasons
{
    public const string SignedOut = "signed-out";
    public const string Idle = "idle";
    public const string Absolute = "absolute";
    public const string SessionLimit = "session-limit";
}
