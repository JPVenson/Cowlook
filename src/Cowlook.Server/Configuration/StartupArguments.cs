namespace Cowlook.Server.Configuration;

/// <param name="ConfigurationFile">Null if none was named, empty if there is none on purpose.</param>
/// <param name="RootDirectory">Holds <c>config</c>, <c>secrets</c> and <c>keys</c>.</param>
/// <param name="IsStrict">Whether warnings count as errors.</param>
internal sealed record StartupArguments(
    bool IsCheckOnly, string? ConfigurationFile, string RootDirectory, ConfigurationProcess Process, bool PrintsSettings, bool IsStrict)
{
    public const string Usage = """
        Usage: Cowlook.Server [serve] [--config <file>]
               Cowlook.Server broker [--config <file>]
               Cowlook.Server check-config [--config <file>] [--broker] [--print] [--strict]
        """;

    /// <returns>Null if the arguments make no sense.</returns>
    public static StartupArguments? Parse(string[] args)
    {
        var isCheckOnly = args is ["check-config", ..];
        var hasVerb = args is ["serve" or "broker" or "check-config", ..];
        var result = new StartupArguments(isCheckOnly, Environment.GetEnvironmentVariable("COWLOOK_CONFIG_FILE"),
            Environment.GetEnvironmentVariable("COWLOOK_ROOT_DIRECTORY") is { Length: > 0 } root ? Path.GetFullPath(root) : "/opt/cowlook",
            args is ["broker", ..] ? ConfigurationProcess.Broker : ConfigurationProcess.Server, PrintsSettings: false, IsStrict: false);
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
                case ["--print", ..] when isCheckOnly:
                    result = result with { PrintsSettings = true };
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
