namespace Cowlook.Server.Configuration;

/// <summary>Exit codes of the executable, after sysexits.h.</summary>
internal static class ExitCodes
{
    public const int Success = 0;
    public const int Usage = 64;
    public const int Unavailable = 69;
    public const int InvalidConfiguration = 78;
}
