namespace Cowlook.Server.Services;

/// <summary>Names of the lines in the audit log (architecture/03, section 12).</summary>
internal static class AuditEvents
{
    public const string SignedIn = "session.signed-in";
    public const string SignInFailed = "session.sign-in-failed";
    public const string SessionEnded = "session.ended";
    public const string AppPasswordCreated = "app-password.created";
    public const string AppPasswordReleased = "app-password.released";
    public const string AppPasswordEnded = "app-password.ended";
}
