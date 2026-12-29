using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Providers.Dav.Tests;

public sealed class CompositionTests
{
    [Fact]
    public void One_call_registers_everything()
    {
        using var services = new ServiceCollection()
            .AddCowlookDav([Server("own", "https://mail.example.org/SOGo/dav"), Server("other", "https://dav.example.net/")])
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        Assert.NotNull(services.GetRequiredService<ICalendarObjectParser>());
        Assert.NotNull(services.GetRequiredService<ICalendarObjectEditor>());
        Assert.NotNull(services.GetRequiredService<IRecurrenceExpander>());
        Assert.NotNull(services.GetRequiredService<ITimeZoneCatalog>());
        Assert.NotNull(services.GetRequiredService<OccurrenceBuilder>());
        Assert.NotNull(services.GetRequiredService<IContactCardParser>());
        Assert.NotNull(services.GetRequiredService<IContactCardEditor>());
        var providers = services.GetRequiredService<IGroupwareProviderFactory>().Open("other", new("me@example.org", new TestCredentials("me@example.org", "x")));
        Assert.NotNull(providers.Calendars);
        Assert.NotNull(providers.Contacts);
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddCowlookDav([Server("own", "http://mail.example.org/")]));
    }

    [Fact]
    public void A_server_without_calendars_gets_no_client()
    {
        using var services = new ServiceCollection().AddCowlookDav([Server("own", "https://mail.example.org/SOGo/dav")]).BuildServiceProvider();
        var factory = services.GetRequiredService<IGroupwareProviderFactory>();
        Assert.Equal(ProviderErrorKind.NotSupported,
            Assert.Throws<ProviderException>(() => factory.Open("other", new("me@example.org", new TestCredentials("me@example.org", "x")))).Kind);
    }

    [Fact]
    public void Nothing_but_the_registration_is_public() =>
        Assert.Equal([nameof(DavDialect), nameof(DavOptions), nameof(DavServiceCollectionExtensions)],
            typeof(DavOptions).Assembly.GetExportedTypes().Select(type => type.Name).Order(StringComparer.Ordinal));

    [Fact]
    public void A_credential_does_not_print_its_secret() =>
        Assert.DoesNotContain("s3cret", $"{new GroupwareCredential("me@example.org", "s3cret")} {new GroupwareAccount("me@example.org", new TestCredentials("a", "s3cret"))}",
            StringComparison.Ordinal);

    private static KeyValuePair<string, DavOptions> Server(string id, string address) => new(id, new() { BaseUrl = new(address) });
}
