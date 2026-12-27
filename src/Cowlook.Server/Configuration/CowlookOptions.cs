using Cowlook.Core.Sessions;

namespace Cowlook.Server.Configuration;

/// <summary>Everything under <c>Cowlook</c>, read and checked once at start.</summary>
internal sealed record CowlookOptions(HostingOptions Hosting, SessionPolicy Session, StorageOptions Storage)
{
    private static readonly HashSet<string> Sections = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cowlook", "Cowlook:Hosting", "Cowlook:Session", "Cowlook:Storage", "Cowlook:Storage:Database"
    };

    private static readonly HashSet<string> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cowlook:Hosting:PublicUrl",
        "Cowlook:Session:IdleTimeout", "Cowlook:Session:AbsoluteTimeout",
        "Cowlook:Storage:Database:ConnectionString", "Cowlook:Storage:Database:PasswordFile"
    };

    /// <exception cref="ConfigurationFinding">A key is unknown or a value is not acceptable.</exception>
    public static CowlookOptions Read(IConfiguration configuration, IHostEnvironment environment)
    {
        CheckKeys(configuration);
        return new(HostingOptions.Read(configuration, requireHttps: !environment.IsDevelopment()),
            SessionPolicyReader.Read(configuration), StorageOptions.Read(configuration));
    }

    /// <exception cref="ConfigurationFinding">A section holds a value, or a key is unknown.</exception>
    public static void CheckKeys(IConfiguration configuration)
    {
        foreach (var (key, value) in configuration.GetSection("Cowlook").AsEnumerable())
        {
            if (Sections.Contains(key))
            {
                // Hosts pass the names of sections as empty arguments. That is no value.
                if (!string.IsNullOrEmpty(value))
                {
                    throw new ConfigurationFinding($"CFG201 Expected an object at {key}.");
                }
            }
            else if (!Keys.Contains(key))
            {
                throw new ConfigurationFinding($"CFG201 Unknown configuration key {key}.");
            }
        }
    }
}
