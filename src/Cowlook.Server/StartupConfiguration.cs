using Cowlook.Core;

namespace Cowlook.Server;

internal static class StartupConfiguration
{
    // The development preview has no database or provider secrets. Only these keys are active.
    private static readonly HashSet<string> KnownKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cowlook", "Cowlook:Hosting", "Cowlook:Hosting:PublicUrl", "Cowlook:Session",
        "Cowlook:Session:IdleTimeout", "Cowlook:Session:AbsoluteTimeout"
    };

    internal static int Configure(WebApplicationBuilder builder, string[] args, out bool checkOnly)
    {
        checkOnly = args is ["check-config", ..];
        var options = args is ["serve" or "check-config", ..] ? args[1..] : args;
        string? file = Environment.GetEnvironmentVariable("COWLOOK_CONFIG_FILE");
        if (options is ["--config", var path] && !string.IsNullOrWhiteSpace(path) && !path.StartsWith("--", StringComparison.Ordinal))
        {
            file = path;
        }
        else if (options.Length != 0 && (args[0] is "serve" or "check-config" || !AreHostOptions(options)))
        {
            Console.Error.WriteLine("Usage: Cowlook.Server [serve|check-config] [--config <file>]");
            return 64;
        }

        var configuration = builder.Configuration;
        if (file is null && File.Exists("/opt/cowlook/config/cowlook.json"))
        {
            file = "/opt/cowlook/config/cowlook.json";
        }

        if (!string.IsNullOrEmpty(file))
        {
            try
            {
                // Load once. Only application settings may come from the installation file.
                using var stream = File.OpenRead(file);
                var source = new ConfigurationBuilder().AddJsonStream(stream).Build();
                foreach (var key in KnownKeys)
                {
                    if (key.Count(ch => ch == ':') < 2 && source[key] is not null)
                    {
                        Console.Error.WriteLine($"CFG201 Expected an object at {key}.");
                        return 78;
                    }
                }
                foreach (var section in source.GetChildren())
                {
                    if (!section.Key.Equals("Cowlook", StringComparison.OrdinalIgnoreCase)
                        && !section.Key.Equals("Logging", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.Error.WriteLine($"CFG140 Ignoring unsupported section {section.Key}.");
                    }
                }
                configuration.AddInMemoryCollection(source.AsEnumerable()
                    .Where(pair => pair.Key.Equals("Cowlook", StringComparison.OrdinalIgnoreCase)
                        || pair.Key.StartsWith("Cowlook:", StringComparison.OrdinalIgnoreCase)
                        || pair.Key.StartsWith("Logging:LogLevel:", StringComparison.OrdinalIgnoreCase)));
                configuration.AddEnvironmentVariables();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or FormatException or System.Text.Json.JsonException)
            {
                Console.Error.WriteLine("CFG100 Cannot load the installation file. Check the path, access and JSON syntax.");
                return 78;
            }
        }

        try
        {
            foreach (var setting in configuration.GetSection("Cowlook").AsEnumerable())
            {
                if (!KnownKeys.Contains(setting.Key))
                {
                    Console.Error.WriteLine($"CFG201 Unknown configuration key {setting.Key}.");
                    return 78;
                }
            }
            CowlookOptionsValidator.Validate(configuration, builder.Environment);
        }
        catch (InvalidOperationException error)
        {
            Console.Error.WriteLine(error.Message);
            return 78;
        }
        return 0;
    }

    // ASP.NET Core hosts, including WebApplicationFactory, pass their own settings to the entry point.
    private static bool AreHostOptions(string[] options)
    {
        return options is ["--urls", _] || options.All(option =>
            option.StartsWith("--", StringComparison.Ordinal) && option.Contains('=', StringComparison.Ordinal)
            && !option.StartsWith("--config=", StringComparison.OrdinalIgnoreCase));
    }
}
