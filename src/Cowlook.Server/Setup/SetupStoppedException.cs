namespace Cowlook.Server.Setup;

/// <summary>Somebody has ended the set-up, or there is nobody who answers.</summary>
internal sealed class SetupStoppedException(string message, int exitCode) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
