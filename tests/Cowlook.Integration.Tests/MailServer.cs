using System.Diagnostics;
using System.Text.RegularExpressions;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Mail;
using Cowlook.Providers.Imap;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MimeKit;

namespace Cowlook.Integration.Tests;

/// <summary>
/// The Dovecot of the development environment, except that every address exists and has the same password. Each test invents
/// its own people.
/// </summary>
public sealed partial class MailServer : IAsyncDisposable
{
    public const string Password = "integration-only";
    private const int ImapPort = 143;
    private const int SievePort = 4190;
    private const int DeliveryPort = 24;
    private const string Image = "cowlook-test-dovecot:latest";

    private IContainer? _container;

    /// <summary>The one of the shared server. All servers of a run use it.</summary>
    public static MailServer Current { get; private set; } = null!;

    public EndpointOptions Imap => new(_container!.Hostname, _container.GetMappedPublicPort(ImapPort)) { Security = TransportSecurity.None };

    public EndpointOptions Sieve => new(_container!.Hostname, _container.GetMappedPublicPort(SievePort)) { Security = TransportSecurity.None };

    /// <summary>Where mail arrives, after which the filters run.</summary>
    public EndpointOptions Delivery => new(_container!.Hostname, _container.GetMappedPublicPort(DeliveryPort));

    public BackEndOptions BackEnd => new("mail", "imap", "Test mail", "localhost", new("https://localhost/"), null, null,
        new("", new("", ""), new("", ""), "tests"), new(Imap, 100), new("localhost", 25) { Security = TransportSecurity.None }, new(true, true, false), new(Sieve));

    public async Task StartAsync()
    {
        var directory = Path.Combine(FindRepository(), "deploy", "dev", "dovecot");
        await BuildAsync(directory);
        var configuration = PasswordDatabase().Replace(await File.ReadAllTextAsync(Path.Combine(directory, "dovecot.conf")), $$"""
            passdb {
              driver = static
              args = password={{Password}}
            }
            userdb {
              driver = static
              args = uid=5000 gid=5000 home=/var/mail/%u
            }

            # Nothing here outlives the tests, so nothing has to wait for the disk.
            mail_fsync = never
            # Every test invents people, and each of them stays connected for a while.
            default_process_limit = 2000
            default_client_limit = 6000
            service imap-login {
              service_count = 0
              process_min_avail = 2
              client_limit = 2000
            }

            # Every connection is a process of its own, and an account has two.
            service imap {
              process_limit = 4000
            }

            """);

        // The kernel tells one user about changes of at most 128 mailboxes at a time, for all containers of the machine together.
        // A whole run watches more. Beyond that Dovecot looks by itself, but only every 30 seconds.
        configuration += "\nmailbox_idle_check_interval = 1 secs\n";
        _container = new ContainerBuilder(Image).WithName($"cowlook-integration-mail-{Guid.NewGuid():N}")
            .WithResourceMapping(System.Text.Encoding.UTF8.GetBytes(configuration), FilePath.Of("/etc/dovecot/dovecot.conf"))

            // With the usual 1024 the server drops connections as soon as enough people were invented.
            .WithCreateParameterModifier(parameters => parameters.HostConfig!.Ulimits = [new() { Name = "nofile", Soft = 65536, Hard = 65536 }])
            .WithPortBinding(ImapPort, assignRandomHostPort: true)
            .WithPortBinding(SievePort, assignRandomHostPort: true).WithPortBinding(DeliveryPort, assignRandomHostPort: true).Build();
        await _container.StartAsync();

        // The clock of a WSL machine can step back, so waiting for a line in the log is not reliable.
        Current = this;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var client = await OpenAsync("ready@example.test");
                return;
            }
            catch (Exception exception) when (attempt < 100 && exception is IOException or System.Net.Sockets.SocketException or ProtocolException)
            {
                await Task.Delay(100);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>A connection as cowlook makes it.</summary>
    /// <param name="endpoint">Another way to it, or null for the direct one.</param>
    internal async Task<Core.Mail.IMailStore> ConnectAsync(string address, EndpointOptions? endpoint = null)
    {
        var store = Open(endpoint);
        await store.ConnectAsync(new BackEndCredential(address, Password, "test", BackEnd.Id), CancellationToken.None);
        return store;
    }

    internal Core.Mail.IMailStore Open(EndpointOptions? endpoint = null) =>
        new ImapMailStoreFactory(new(endpoint is null ? BackEnd : BackEnd with { Imap = new(endpoint, 100) }, [])).Create();

    /// <summary>Runs a shell command as the administrator of the mail server.</summary>
    public async Task ExecuteAsync(string script)
    {
        var result = await _container!.ExecAsync(["sh", "-c", script]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"{script}: {result.Stderr}");
        }
    }

    public async Task<int> CountAsync(string address, string folder)
    {
        using var client = await OpenAsync(address);
        try
        {
            var found = await client.GetFolderAsync(folder);
            await found.StatusAsync(StatusItems.Count);
            return found.Count;
        }
        catch (FolderNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>Another mail program of the same person.</summary>
    public async Task<ImapClient> OpenAsync(string address)
    {
        var client = new ImapClient();
        await client.ConnectAsync(Imap.Host, Imap.Port, SecureSocketOptions.None);
        await client.AuthenticateAsync(address, Password);
        return client;
    }

    /// <summary>Puts messages into a folder, oldest first and a minute apart.</summary>
    public async Task<IReadOnlyList<uint>> DeliverAsync(string address, string folder, params MimeMessage[] messages)
    {
        using var client = await OpenAsync(address);
        var target = await client.GetFolderAsync(folder);

        // All at once: whoever watches the folder sees none of them before the others.
        var requests = messages.Index().Select(entry => new AppendRequest(entry.Item, MessageFlags.None, entry.Item.Date.AddMinutes(entry.Index))).ToList<IAppendRequest>();
        return [.. (await target.AppendAsync(requests)).Select(uid => uid.Id)];
    }

    public static MimeMessage Letter(string subject, string text = "Hello", string from = "Ben Carter <ben@example.org>", string to = "me@example.test") => new(
        InternetAddressList.Parse(from), InternetAddressList.Parse(to), subject, new TextPart("plain") { Text = text })
    {
        Date = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), MessageId = $"{Guid.NewGuid():N}@example.org"
    };

    /// <summary>With the command line, because the Dockerfile needs BuildKit, which the library does not use.</summary>
    private static async Task BuildAsync(string directory)
    {
        using var build = Process.Start(new ProcessStartInfo("docker", ["build", "--quiet", "--tag", Image, directory])
        {
            RedirectStandardOutput = true, RedirectStandardError = true
        })!;
        var error = build.StandardError.ReadToEndAsync();
        await build.StandardOutput.ReadToEndAsync();
        await build.WaitForExitAsync();
        if (build.ExitCode != 0)
        {
            throw new InvalidOperationException($"The mail server's image cannot be built: {await error}");
        }
    }

    internal static string FindRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Cowlook.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The repository was not found.");
        }

        return directory.FullName;
    }

    [GeneratedRegex(@"passdb \{.*?\}\s*userdb \{.*?\}\s*", RegexOptions.Singleline)]
    private static partial Regex PasswordDatabase();
}
