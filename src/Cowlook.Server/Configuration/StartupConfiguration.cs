using System.Text.Json;

namespace Cowlook.Server.Configuration;

/// <summary>Reads the command line and merges the installation file into the configuration.</summary>
internal static class StartupConfiguration
{
    private const string DefaultFile = "/opt/cowlook/config/cowlook.json";

    /// <returns>An exit code, and the options if it is <see cref="ExitCodes.Success"/>.</returns>
    public static int Load(WebApplicationBuilder builder, string[] args, out bool checkOnly, out CowlookOptions? options)
    {
        options = null;
        checkOnly = args is ["check-config", ..];
        var hasVerb = args is ["serve" or "check-config", ..];
        var arguments = hasVerb ? args[1..] : args;
        var file = Environment.GetEnvironmentVariable("COWLOOK_CONFIG_FILE");
        if (arguments is ["--config", var path] && !string.IsNullOrWhiteSpace(path) && !path.StartsWith("--", StringComparison.Ordinal))
        {
            file = path;
        }
        else if (arguments.Length != 0 && (hasVerb || !AreHostOptions(arguments)))
        {
            Console.Error.WriteLine("Usage: Cowlook.Server [serve|check-config] [--config <file>]");
            return ExitCodes.Usage;
        }

        // An empty variable declares that there is no installation file.
        file ??= File.Exists(DefaultFile) ? DefaultFile : "";
        try
        {
            if (file.Length != 0)
            {
                AddInstallationFile(builder.Configuration, file);
            }

            options = CowlookOptions.Read(builder.Configuration, builder.Environment);
            return ExitCodes.Success;
        }
        catch (ConfigurationFinding finding)
        {
            Console.Error.WriteLine(finding.Message);
            return ExitCodes.InvalidConfiguration;
        }
    }

    private static void AddInstallationFile(ConfigurationManager configuration, string file)
    {
        IConfigurationRoot source;
        try
        {
            using var stream = File.OpenRead(file);
            source = new ConfigurationBuilder().AddJsonStream(stream).Build();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
            or FormatException or JsonException)
        {
            throw new ConfigurationFinding("CFG100 Cannot load the installation file. Check the path, access and JSON syntax.");
        }

        CowlookOptions.CheckKeys(source);
        foreach (var section in source.GetChildren().Where(section => !IsNamed(section, "Cowlook") && !IsNamed(section, "Logging")))
        {
            Console.Error.WriteLine($"CFG140 Ignoring unsupported section {section.Key}.");
        }

        // Only cowlook's own keys and the log levels may come from the installation file.
        configuration.AddInMemoryCollection(source.AsEnumerable().Where(pair =>
            pair.Key.StartsWith("Cowlook:", StringComparison.OrdinalIgnoreCase)
            || pair.Key.StartsWith("Logging:LogLevel:", StringComparison.OrdinalIgnoreCase)));
        configuration.AddEnvironmentVariables();
    }

    private static bool IsNamed(IConfigurationSection section, string name) =>
        section.Key.Equals(name, StringComparison.OrdinalIgnoreCase);

    // ASP.NET Core hosts, including WebApplicationFactory, pass their own settings to the entry point.
    private static bool AreHostOptions(string[] arguments) =>
        arguments is ["--urls", _] || arguments.All(argument =>
            argument.StartsWith("--", StringComparison.Ordinal) && argument.Contains('=', StringComparison.Ordinal)
            && !argument.StartsWith("--config=", StringComparison.OrdinalIgnoreCase));
}
