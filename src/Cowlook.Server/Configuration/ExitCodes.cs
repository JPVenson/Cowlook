namespace Cowlook.Server.Configuration;

/// <summary>Exit codes of the executable, after sysexits.h.</summary>
internal static class ExitCodes
{
    public const int Success = 0;

    /// <summary>The server answers, but not everything works.</summary>
    public const int NotHealthy = 1;

    public const int Usage = 64;
    public const int NoSuchPerson = 67;
    public const int Unavailable = 69;
    public const int InvalidConfiguration = 78;
}
