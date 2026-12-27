using System.Data.Common;

namespace Cowlook.Server.Configuration;

/// <summary>How to reach PostgreSQL. The password comes from a file only (D-68) and is read when it is needed.</summary>
internal sealed record StorageOptions(string ConnectionString, string PasswordFile)
{
    private const string ConnectionStringKey = "Cowlook:Storage:Database:ConnectionString";
    private const string PasswordFileKey = "Cowlook:Storage:Database:PasswordFile";
    private const int MaxSecretBytes = 64 * 1024;

    public static StorageOptions Read(IConfiguration configuration)
    {
        var options = new StorageOptions(configuration[ConnectionStringKey] ?? "", configuration[PasswordFileKey] ?? "");
        _ = options.CreateConnectionString();
        return options;
    }

    /// <summary>The connection string with the password. It must not be logged.</summary>
    public string CreateConnectionString()
    {
        var builder = new DbConnectionStringBuilder();
        try
        {
            builder.ConnectionString = ConnectionString;
        }
        catch (ArgumentException)
        {
            throw new ConfigurationFinding($"CFG202 {ConnectionStringKey} is not a connection string.");
        }

        if (!builder.ContainsKey("Host"))
        {
            throw new ConfigurationFinding($"CFG203 {ConnectionStringKey} must name a Host.");
        }

        if (builder.ContainsKey("Password") || builder.ContainsKey("Pwd"))
        {
            throw new ConfigurationFinding($"CFG410 {ConnectionStringKey} must not contain a password. Use {PasswordFileKey}.");
        }

        builder["Password"] = ReadPassword();
        return builder.ConnectionString;
    }

    private string ReadPassword()
    {
        try
        {
            var file = new FileInfo(PasswordFile);
            if (Path.IsPathFullyQualified(PasswordFile) && file is { Exists: true, Length: > 0 and <= MaxSecretBytes })
            {
                var text = File.ReadAllText(PasswordFile);
                var password = text.EndsWith('\n') ? text[..^1].TrimEnd('\r') : text;
                if (password.Length != 0)
                {
                    return password;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Reported below like every other unusable file.
        }

        throw new ConfigurationFinding(
            $"CFG400 {PasswordFileKey} must be the absolute path of a readable, non-empty file of at most 64 KiB.");
    }
}
