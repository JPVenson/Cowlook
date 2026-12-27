namespace Cowlook.Contracts;

/// <summary>Why there is no session, or no longer one.</summary>
public static class SignInReasons
{
    /// <summary>The browser has no session that the server knows.</summary>
    public const string None = "none";

    public const string SignedOut = "signed-out";
    public const string Idle = "idle";
    public const string Absolute = "absolute";
    public const string SessionLimit = "session-limit";
}
