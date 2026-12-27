using Cowlook.Server.Configuration;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Cowlook.Tests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData("https://user:secret@example.test/")]
    [InlineData("mailto:person@example.test")]
    [InlineData("https://example.test/folder")]
    [InlineData("https://example.test/#fragment")]
    [InlineData("/relative")]
    [InlineData("http://localhost?login=yes")]
    public void Invalid_origins_are_refused_without_echoing_the_value(string url)
    {
        var error = Assert.Throws<ConfigurationFinding>(
            () => HostingOptions.Read(Configure(("Hosting:PublicUrl", url)), requireHttps: false));
        Assert.StartsWith("CFG321 Cowlook:Hosting:PublicUrl", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(url, error.Message);
    }

    [Fact]
    public void Plain_http_is_for_development_only()
    {
        var configuration = Configure(("Hosting:PublicUrl", "http://localhost:5000"));
        Assert.Equal("http://localhost:5000", HostingOptions.Read(configuration, requireHttps: false).Origin);
        Assert.Throws<ConfigurationFinding>(() => HostingOptions.Read(configuration, requireHttps: true));
    }

    [Theory]
    [InlineData("00:04:59", "01:00:00")]
    [InlineData("7.00:00:00", "1.00:00:00")]
    [InlineData("00:10:00", "30.00:00:01")]
    [InlineData("yesterday", "02:00:00")]
    public void Sessions_cannot_outlive_the_configured_limits(string idle, string absolute)
    {
        var error = Assert.Throws<ConfigurationFinding>(() => SessionPolicyReader.Read(
            Configure(("Session:IdleTimeout", idle), ("Session:AbsoluteTimeout", absolute))));
        Assert.StartsWith("CFG340 Cowlook:Session:", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=db;Password=hunter2", "CFG410")]
    [InlineData("Host=db;pwd=hunter2", "CFG410")]
    [InlineData("Database=cowlook", "CFG203")]
    [InlineData("nonsense", "CFG202")]
    public void A_connection_string_names_a_host_and_never_a_password(string connectionString, string code)
    {
        var error = Assert.Throws<ConfigurationFinding>(
            () => StorageOptions.Read(Configure(("Storage:Database:ConnectionString", connectionString))));
        Assert.StartsWith(code, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", error.Message);
    }

    [Fact]
    public void The_database_password_comes_from_a_file_without_its_line_break()
    {
        var file = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}.password");
        try
        {
            var configuration = Configure(
                ("Storage:Database:ConnectionString", "Host=db;Username=cowlook"), ("Storage:Database:PasswordFile", file));
            Assert.StartsWith("CFG400", Assert.Throws<ConfigurationFinding>(() => StorageOptions.Read(configuration)).Message,
                StringComparison.Ordinal);

            File.WriteAllText(file, "\n");
            Assert.StartsWith("CFG400", Assert.Throws<ConfigurationFinding>(() => StorageOptions.Read(configuration)).Message,
                StringComparison.Ordinal);

            File.WriteAllText(file, "two words \n");
            var connectionString = new System.Data.Common.DbConnectionStringBuilder
            {
                ConnectionString = StorageOptions.Read(configuration).CreateConnectionString()
            };
            Assert.Equal("two words ", connectionString["Password"]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData("Hosting:PublicUri", "Unknown configuration key Cowlook:Hosting:PublicUri")]
    [InlineData("Storage:Database", "Expected an object at Cowlook:Storage:Database")]
    public void A_misspelt_or_misplaced_key_is_an_error(string key, string message)
    {
        var error = Assert.Throws<ConfigurationFinding>(() => CowlookOptions.CheckKeys(Configure((key, "value"))));
        Assert.Contains(message, error.Message);
    }

    private static IConfiguration Configure(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting =>
            KeyValuePair.Create("Cowlook:" + setting.Key, (string?)setting.Value))).Build();
}
