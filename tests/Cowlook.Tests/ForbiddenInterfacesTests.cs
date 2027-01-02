using System.Text.RegularExpressions;
using Xunit;

namespace Cowlook.Tests;

/// <summary>
/// Interfaces that are easy to use in a way nobody sees (architecture/10-security.md, 14.2). Each may be used in a few files that were looked at.
/// Whoever needs one elsewhere adds the file here, which is the moment to read section 14.3.
/// </summary>
public sealed class ForbiddenInterfacesTests
{
    private static readonly (string What, string Pattern, string[] Allowed)[] Rules =
    [
        ("Markup that is not encoded. Mail is shown in its frame and nowhere else.", @"MarkupString|AddMarkupContent", []),
        ("Connections. What strangers can name goes through OutboundGuard.", @"new HttpClient\(|SocketsHttpHandler|HttpClientHandler|\bSocket\(|TcpClient|TcpListener|UdpClient|SmtpClient|ClientWebSocket",
        [
            "Cowlook.Client/Program.cs", "Cowlook.Core/Configuration/WebDetour.cs", "Cowlook.Core/Mail/ProbeReport.cs", "Cowlook.Providers.Dav/DavProbe.cs", "Cowlook.Providers.Dav/Protocol/DavClient.cs", "Cowlook.Providers.Dav/SogoSettingsSource.cs", "Cowlook.Providers.Graph/GraphServiceCollectionExtensions.cs",
            "Cowlook.Providers.Imap/ServerConnector.cs", "Cowlook.Providers.Mailcow/Api/MailcowHttp.cs", "Cowlook.Providers.Mailcow/Broker/BrokerClient.cs",
            "Cowlook.Providers.Sieve/Protocol/ManageSieveClient.cs", "Cowlook.Server/Management/ManagementClient.cs", "Cowlook.Server/Management/ManagementSocket.cs", "Cowlook.Server/Services/Dmarc/DnsTexts.cs", "Cowlook.Server/Services/Groupware/CalendarFeedClient.cs",
            "Cowlook.Server/Services/Keys/KeyDirectoryClient.cs", "Cowlook.Server/Services/Mail/RemoteImageClient.cs", "Cowlook.Server/Services/Notices/PushClient.cs", "Cowlook.Server/Services/Operations/ImageRegistry.cs",
            "Cowlook.Server/Services/OutboundGuard.cs", "Cowlook.Server/Setup/DockerEngine.cs", "Cowlook.Server/Setup/NeighbourScan.cs", "Cowlook.Server/Setup/ShownCertificate.cs"
        ]),
        ("Files as an answer. SafeFileResult decides by the content what a browser may show.", @"FileStreamResult|PhysicalFile|FileContentResult|VirtualFile|return File\(",
            ["Cowlook.Server/Controllers/KeyDirectoryController.cs", "Cowlook.Server/Controllers/PublishedCalendarsController.cs"]),
        ("SQL as a text. Values go in as parameters.", @"NpgsqlCommand|CommandText|ExecuteSqlRaw|FromSqlRaw|SqlQueryRaw", ["Cowlook.Persistence/SingleInstanceLock.cs"]),
        ("Other programs.", @"Process\.Start|new Process\b|ProcessStartInfo", []),
        ("The address a browser claims to have used. It only chooses among those of Hosting, and links are built from these.", @"Request\.Host|Headers\.Host\b|GetDisplayUrl|GetEncodedUrl",
            ["Cowlook.Server/Http/PublicAddressMiddleware.cs"])
    ];

    public static TheoryData<int> Numbers => [.. Enumerable.Range(0, Rules.Length)];

    [Theory]
    [MemberData(nameof(Numbers))]
    public void A_dangerous_interface_is_used_only_where_somebody_has_looked(int number)
    {
        var (what, pattern, allowed) = Rules[number];
        var root = Path.Combine(ArchitectureTests.RepositoryRoot(), "src");
        var users = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(path => Path.GetExtension(path) is ".cs" or ".razor")
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal) && !path.Contains("/Migrations/", StringComparison.Ordinal))
            .Where(path => Regex.IsMatch(File.ReadAllText(Path.Combine(root, path)), pattern)).Order(StringComparer.Ordinal);
        Assert.True(allowed.SequenceEqual(users), $"{what} The files are: {string.Join(", ", users)}");
    }

    /// <summary>A text from outside must not keep a processor busy for minutes, whatever an expression makes of it. It has to be the first statement: the first expression reads the limit.</summary>
    [Fact]
    public void Every_regular_expression_of_the_server_has_an_end()
    {
        var program = File.ReadAllLines(Path.Combine(ArchitectureTests.RepositoryRoot(), "src", "Cowlook.Server", "Program.cs"));
        Assert.StartsWith("AppDomain.CurrentDomain.SetData(\"REGEX_DEFAULT_MATCH_TIMEOUT\"", program.First(line => line.Length > 0 && !line.StartsWith("using ", StringComparison.Ordinal) && !line.StartsWith("//", StringComparison.Ordinal)), StringComparison.Ordinal);
    }
}
