using Cowlook.Server.Management;

namespace Cowlook.Server.Configuration;

/// <param name="ConfigurationFile">Null if none was named, empty if there is none on purpose.</param>
/// <param name="RootDirectory">Holds <c>config</c>, <c>secrets</c> and <c>keys</c>.</param>
/// <param name="IsStrict">Whether warnings count as errors.</param>
/// <param name="IsProbing">Whether the check also knocks at everything the configuration names.</param>
/// <param name="StoreCommand">Work at the database instead of a server, or null.</param>
internal sealed record StartupArguments(
    bool IsCheckOnly, string? ConfigurationFile, string RootDirectory, ConfigurationProcess Process, bool PrintsSettings, bool IsStrict,
    StoreCommand? StoreCommand = null, bool IsProbing = false)
{
    public const string Usage = $"""
        Usage: Cowlook.Server [serve] [--config <file>]
               Cowlook.Server setup
               Cowlook.Server broker [--config <file>]
               Cowlook.Server check-config [--config <file>] [--broker] [--probe] [--print] [--strict]
               Cowlook.Server migrate [--config <file>] [--status]
               Cowlook.Server restore-finalize [--config <file>]
        {OperatorCommand.Usage}
        """;

    /// <summary>Holds configuration, secrets and keys, and tells two installations on one machine apart.</summary>
    public static string FindRootDirectory() =>
        Environment.GetEnvironmentVariable("COWLOOK_ROOT_DIRECTORY") is { Length: > 0 } root ? Path.GetFullPath(root) : "/opt/cowlook";

    /// <returns>Null if the arguments make no sense.</returns>
    public static StartupArguments? Parse(string[] args)
    {
        var isCheckOnly = args is ["check-config", ..];
        var hasVerb = args is ["serve" or "broker" or "check-config" or "migrate" or "restore-finalize", ..];
        var result = new StartupArguments(isCheckOnly, Environment.GetEnvironmentVariable("COWLOOK_CONFIG_FILE"),
            FindRootDirectory(), args is ["broker", ..] ? ConfigurationProcess.Broker : ConfigurationProcess.Server, PrintsSettings: false, IsStrict: false,
            args switch
            {
                ["migrate", ..] => Management.StoreCommand.Migrate,
                ["restore-finalize", ..] => Management.StoreCommand.FinalizeRestore,
                _ => null
            });
        for (var rest = hasVerb ? args.AsSpan(1) : args; rest.Length != 0;)
        {
            switch (rest)
            {
                case ["--config", var file, ..] when file.Length != 0 && !file.StartsWith("--", StringComparison.Ordinal):
                    result = result with { ConfigurationFile = file };
                    rest = rest[2..];
                    continue;
                case ["--broker", ..] when isCheckOnly:
                    result = result with { Process = ConfigurationProcess.Broker };
                    break;
                case ["--probe", ..] when isCheckOnly:
                    result = result with { IsProbing = true };
                    break;
                case ["--print", ..] when isCheckOnly:
                    result = result with { PrintsSettings = true };
                    break;
                case ["--status", ..] when result.StoreCommand == Management.StoreCommand.Migrate:
                    result = result with { StoreCommand = Management.StoreCommand.ShowSchema };
                    break;
                case ["--strict", ..] when isCheckOnly:
                    result = result with { IsStrict = true };
                    break;
                case ["--urls", _, ..] when !hasVerb:
                    rest = rest[2..];
                    continue;
                // ASP.NET Core hosts, including WebApplicationFactory, pass their own settings to the entry point.
                case [var option, ..] when !hasVerb && option.StartsWith("--", StringComparison.Ordinal) && option.Contains('='):
                    break;
                default:
                    return null;
            }

            rest = rest[1..];
        }

        return result;
    }
}
