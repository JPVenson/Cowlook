using System.Globalization;

namespace Cowlook.Server.Management;

/// <summary>A verb that asks the running server or broker for something.</summary>
/// <param name="Address">The mailbox it is about, or null for everybody.</param>
/// <param name="IsEverywhere">For <see cref="OperatorVerb.Sweep"/>: every mailbox of mailcow, and what is in use as well.</param>
internal sealed record OperatorCommand(OperatorVerb Verb, string? Address = null, bool IsJson = false, bool WithUserData = false, DateTimeOffset? Since = null, bool IsEverywhere = false)
{
    public const string Usage = """
               Cowlook.Server status [--json]
               Cowlook.Server healthcheck [--broker]
               Cowlook.Server version
               Cowlook.Server account list [--json]
               Cowlook.Server diagnose <address> [--json]
               Cowlook.Server account purge <address>|--all
               Cowlook.Server account purge <address> --with-user-data
               Cowlook.Server session end <address>|--all
               Cowlook.Server audit export --since <time>
               Cowlook.Server app-password sweep [--all]
        """;

    /// <returns>False if the arguments begin with another verb. A command that is null means that they make no sense.</returns>
    public static bool TryParse(string[] args, out OperatorCommand? command)
    {
        command = args switch
        {
            ["status"] => new(OperatorVerb.Status),
            ["status", "--json"] => new(OperatorVerb.Status, IsJson: true),
            ["healthcheck"] => new(OperatorVerb.HealthCheck),
            ["healthcheck", "--broker"] => new(OperatorVerb.BrokerHealthCheck),
            ["version"] => new(OperatorVerb.Version),
            ["account", "list"] => new(OperatorVerb.List),
            ["account", "list", "--json"] => new(OperatorVerb.List, IsJson: true),
            ["diagnose", var address] when IsAddress(address) => new(OperatorVerb.Diagnose, address),
            ["diagnose", var address, "--json"] when IsAddress(address) => new(OperatorVerb.Diagnose, address, IsJson: true),
            ["account", "purge", "--all"] => new(OperatorVerb.Purge),
            ["account", "purge", var address] when IsAddress(address) => new(OperatorVerb.Purge, address),

            // Everybody with everything is no command. That is a new database.
            ["account", "purge", var address, "--with-user-data"] when IsAddress(address) => new(OperatorVerb.Purge, address, WithUserData: true),
            ["session", "end", "--all"] => new(OperatorVerb.EndSessions),
            ["session", "end", var address] when IsAddress(address) => new(OperatorVerb.EndSessions, address),
            ["audit", "export", "--since", var time] when DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var since) =>
                new(OperatorVerb.ExportAudit, Since: since),
            ["app-password", "sweep"] => new(OperatorVerb.Sweep),
            ["app-password", "sweep", "--all"] => new(OperatorVerb.Sweep, IsEverywhere: true),
            _ => null
        };
        return args is ["status" or "healthcheck" or "version" or "account" or "diagnose" or "session" or "audit" or "app-password", ..];
    }

    private static bool IsAddress(string value) => value.Contains('@', StringComparison.Ordinal) && !value.StartsWith('-');
}
