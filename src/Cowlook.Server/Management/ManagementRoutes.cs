namespace Cowlook.Server.Management;

internal static class ManagementRoutes
{
    public const string Live = "/health/live";
    public const string Ready = "/health/ready";
    public const string Status = "/status";
    public const string People = "/account-list";
    public const string EndSessions = "/people/end-sessions";
    public const string Purge = "/people/purge";
    public const string Audit = "/audit";

    /// <summary>Of the broker.</summary>
    public const string Sweep = "/app-passwords/sweep";
    public const string Everywhere = "everywhere";
}
