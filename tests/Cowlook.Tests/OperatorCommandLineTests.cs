using Cowlook.Server.Configuration;
using Cowlook.Server.Management;
using Xunit;

namespace Cowlook.Tests;

public sealed class OperatorCommandLineTests
{
    [Theory]
    [InlineData("status", nameof(OperatorVerb.Status), null), InlineData("healthcheck --broker", nameof(OperatorVerb.BrokerHealthCheck), null)]
    [InlineData("account purge --all", nameof(OperatorVerb.Purge), null), InlineData("account purge a@b.test --with-user-data", nameof(OperatorVerb.Purge), "a@b.test")]
    [InlineData("session end a@b.test", nameof(OperatorVerb.EndSessions), "a@b.test"), InlineData("audit export --since 2026-01-01", nameof(OperatorVerb.ExportAudit), null)]
    [InlineData("app-password sweep", nameof(OperatorVerb.Sweep), null), InlineData("app-password sweep --all", nameof(OperatorVerb.Sweep), null)]
    public void A_command_says_what_and_about_whom(string line, string verb, string? address)
    {
        Assert.True(OperatorCommand.TryParse(line.Split(' '), out var command));
        Assert.Equal((verb, address), (command?.Verb.ToString(), command?.Address));
    }

    [Theory]
    [InlineData("account"), InlineData("account purge"), InlineData("account purge --with-user-data"), InlineData("account purge --all --with-user-data")]
    [InlineData("account purge alice"), InlineData("session end"), InlineData("session end --everybody"), InlineData("status now"), InlineData("audit export --since yesterday")]
    [InlineData("app-password"), InlineData("app-password sweep --everything"), InlineData("app-password sweep a@b.test")]
    public void What_is_not_understood_does_nothing_but_print_the_usage(string line)
    {
        Assert.True(OperatorCommand.TryParse(line.Split(' '), out var command));
        Assert.Null(command);

        // The program then goes on here, and must not take it for the arguments of a server.
        Assert.Null(StartupArguments.Parse(line.Split(' ')));
    }

    [Fact]
    public void Only_a_check_knocks_at_the_doors()
    {
        Assert.True(StartupArguments.Parse(["check-config", "--broker", "--probe"]) is { IsProbing: true, IsCheckOnly: true, Process: ConfigurationProcess.Broker });
        Assert.False(StartupArguments.Parse(["check-config"])!.IsProbing);
        Assert.Null(StartupArguments.Parse(["serve", "--probe"]));
    }

    [Theory]
    [InlineData("migrate", nameof(StoreCommand.Migrate)), InlineData("migrate --status", nameof(StoreCommand.ShowSchema))]
    [InlineData("restore-finalize", nameof(StoreCommand.FinalizeRestore)), InlineData("serve", null), InlineData("check-config", null)]
    public void Work_at_the_database_needs_no_server(string line, string? command)
    {
        Assert.False(OperatorCommand.TryParse(line.Split(' '), out _));
        Assert.Equal(command, StartupArguments.Parse(line.Split(' '))?.StoreCommand?.ToString());
        Assert.Null(StartupArguments.Parse(["restore-finalize", "--status"]));
    }
}
