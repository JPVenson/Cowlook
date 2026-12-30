using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Cowlook.Core.Mail;
using Cowlook.Server.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Setup;

/// <summary>
/// The verb <c>setup</c> (architecture/02, section 3.8): makes the keys, asks for what only the operator knows, writes the files of the
/// installation and ends when every connection works. It can be repeated, and then goes on with what is missing.
/// </summary>
/// <param name="locate">Finds out where mailcow is.</param>
/// <param name="map">Makes the check go to an address. It says whether that was possible.</param>
/// <param name="check">Tries every connection and writes down what it has found. Null if the settings are wrong.</param>
/// <param name="image">The name this build was published under, or null.</param>
[UnsupportedOSPlatform("windows")]
internal sealed class SetupCommand(
    SetupFiles files, SetupTerminal terminal, Func<string, Task<MailcowPlace>> locate, Func<string, IPAddress, bool> map, Func<Task<IReadOnlyList<ServiceProbe>?>> check,
    IPAddress? gateway, IPAddress? own, string? image)
{
    private const string DefaultImage = "cowlook", ClientIdAnswer = "MAILCOW_CLIENT_ID";

    public static async Task<int> RunAsync()
    {
        // The first process of a container ends only by itself. Whoever stops here comes back to a terminal that shows what is typed.
        using var interrupted = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
        {
            context.Cancel = true;
            Console.WriteLine();
            Environment.Exit(130);
        });
        var root = StartupArguments.FindRootDirectory();
        var (image, terminal, files) = (BuildInfo.Image is { } published ? $"{published}:{BuildInfo.Version.ToString(2)}" : null, SetupTerminal.Open(), new SetupFiles(root));
        if (FindObstacle(root) is { } obstacle)
        {
            Console.Error.WriteLine($"""
                {obstacle} Start the set-up like this, with the directory of your choice before the colon:

                  docker run --rm --interactive --tty --user 0 --volume /opt/cowlook:{root} {image ?? DefaultImage} setup
                """);
            return ExitCodes.Usage;
        }

        return await new SetupCommand(files, terminal, host => MailcowFinder.LocateAsync(host, HostNetwork.Gateway), HostNetwork.Map, () => SetupCheck.RunAsync(files, terminal.Output),
            HostNetwork.Gateway, HostNetwork.Own, image).RunToEndAsync();
    }

    public async Task<int> RunToEndAsync()
    {
        try
        {
            var notes = files.Prepare();
            terminal.Write("Keys and passwords are made. What was there stays.");
            foreach (var note in notes)
            {
                terminal.Write($"Note: {note}");
            }

            if (files.HasSettings())
            {
                terminal.Write("The settings are made: .env and config/cowlook.json stay as they are.");
            }
            else
            {
                await AskForSettingsAsync();
            }

            AskForSecrets();
            while (!await CheckAsync())
            {
                await CorrectAsync();
            }

            DescribeStart();
            return ExitCodes.Success;
        }
        catch (SetupStoppedException stopped)
        {
            terminal.Write();
            terminal.Write($"{stopped.Message} What is written stays. Run the same command again to go on here.");
            return stopped.ExitCode;
        }
    }

    /// <returns>Why nothing can be written here, or null.</returns>
    private static string? FindObstacle(string root)
    {
        if (Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true" && !HostNetwork.IsMounted(root))
        {
            return "The files of the installation have to outlive this container, so it needs a directory of the host.";
        }

        try
        {
            Directory.CreateDirectory(root);
            using var probe = new FileStream(Path.Combine(root, $".probe-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"The user of this container may not write into {root}.";
        }
    }

    private async Task AskForSettingsAsync()
    {
        while (true)
        {
            terminal.Write();
            var mailcow = terminal.Ask("MAILCOW_HOST", "Host name of mailcow", null, SetupPatterns.HostName(), "Press Enter to take what is in brackets.");
            var place = await locate(mailcow);
            terminal.Write(place.IsHere ? "  mailcow answers on this host." : place.Address is null ? "  This name is not known in DNS." : $"  This name leads to {place.Address}.");
            var host = terminal.Ask("COWLOOK_HOST", "Host name cowlook gets", $"webmail.{mailcow[(mailcow.IndexOf('.', StringComparison.Ordinal) + 1)..]}", SetupPatterns.HostName());
            if (host == mailcow)
            {
                throw new SetupStoppedException("cowlook needs a name of its own.", ExitCodes.Usage);
            }

            var name = terminal.Ask("MAILCOW_NAME", "Name people see for the mail server", mailcow[(mailcow.IndexOf('.', StringComparison.Ordinal) + 1)..], SetupPatterns.Name());
            var address = place.IsHere && !terminal.HasAnswer("MAILCOW_ADDRESS") ? SetupSettings.ThisHost
                : terminal.Ask("MAILCOW_ADDRESS", $"Address of mailcow, or {SetupSettings.ThisHost} if it is on this host", place.Address ?? SetupSettings.ThisHost, SetupPatterns.Address());

            // With mailcow somewhere else its nginx cannot be the one of this host.
            var isMailcowProxy = address == SetupSettings.ThisHost && terminal.Ask("COWLOOK_PROXY", "Reverse proxy", place.ServesPages ? "mailcow" : "own", SetupPatterns.Proxy(),
                "Who takes the connections of browsers on port 443: \"own\" is a reverse proxy of yours, \"mailcow\" is mailcow's nginx.") == "mailcow";
            var settings = new SetupSettings(host, mailcow, name, address, isMailcowProxy && gateway is not null ? $"{gateway}" : "127.0.0.1",
                terminal.Take("COWLOOK_SUBNET", "172.30.0.0/24", SetupPatterns.Network()), terminal.Take("BROKER_SUBNET", "172.30.1.0/24", SetupPatterns.Network()),
                image ?? terminal.Ask("COWLOOK_IMAGE", "Name of this image, as in your docker command", DefaultImage, SetupPatterns.Image()),
                terminal.Confirm("COWLOOK_CHECK_VERSION", "Look once a day for a newer version (it asks the registry of the image and sends nothing about you)"),
                terminal.Confirm("COWLOOK_QUARANTINE", "Show people their quarantine", """
                    People can see in cowlook what mailcow's spam filter has held back for them, and have it delivered or delete it. cowlook cannot tell
                    whom you have forbidden that in mailcow, so "yes" is for everybody.
                    """),
                terminal.Confirm("COWLOOK_TEMPORARY_ADDRESSES", "Let people make temporary addresses", """
                    For shops and forums mailcow can make up addresses that end after some time. People find that in cowlook then, and here too "yes" is
                    for everybody.
                    """),
                terminal.Confirm("COWLOOK_SPAM_FILTER", "Let people change their spam filter", """
                    How strict mailcow's spam filter is, whom it lets through and whom it refuses can be different for each mailbox. With "yes" everybody
                    can change that for their own in cowlook.
                    """));
            if (settings.Subnet == settings.BrokerSubnet)
            {
                throw new SetupStoppedException("The two networks have to be different.", ExitCodes.Usage);
            }

            terminal.Write();
            terminal.Write($"cowlook will be https://{host}/, reached at {settings.Bind}:8480. It finds mailcow at {(address == SetupSettings.ThisHost ? "this host" : address)}.");
            if (!terminal.HasAsked || terminal.Confirm(null, "Write this into .env and config/cowlook.json (\"no\" asks again)"))
            {
                files.WriteSettings(settings);
                return;
            }
        }
    }

    /// <summary>What mailcow gives out. It is asked for only if it is missing.</summary>
    private void AskForSecrets()
    {
        if (files.ReadState() is not { } state)
        {
            // The check says what is wrong with the settings.
            return;
        }

        var (needsClient, needsSecret, needsKey) = (!state.HasClientId, !files.Has(SetupFiles.ClientSecret), !files.Has(SetupFiles.ApiKey));
        if (needsClient && terminal.HasAnswer(ClientIdAnswer))
        {
            files.SetClientId(terminal.Take(ClientIdAnswer, "", SetupPatterns.ClientId()));
            needsClient = false;
        }

        if (!needsClient && !needsSecret && !needsKey)
        {
            return;
        }

        terminal.Write($"""

            In mailcow's administration, https://{state.MailcowHost}/admin
              System > Configuration > Access > OAuth2 Apps > Add OAuth2 client
                Redirect URI: {state.RedirectAddress}
              System > Configuration > Access > Administrators > API > Read-Write Access
                Allow API access from: {DescribeCallers(state)}
                Never tick "Skip IP check for API". Use a key that nothing else uses.

            """);
        if (needsClient)
        {
            files.SetClientId(terminal.Ask(null, "Client ID of the OAuth2 app", null, SetupPatterns.ClientId()));
        }

        if (needsSecret)
        {
            AskForSecret(SetupFiles.ClientSecret, "Its client secret (not shown)");
        }

        if (needsKey)
        {
            AskForSecret(SetupFiles.ApiKey, "The API key (not shown)");
        }
    }

    private void AskForSecret(string file, string question)
    {
        string secret;
        do
        {
            secret = terminal.ReadSecret($"{question}: ");
        }
        while (secret.Length == 0);
        files.SetSecret(file, secret);
    }

    /// <summary>Which address mailcow sees depends on what stands in front of it.</summary>
    private string DescribeCallers(SetupState state) => !state.IsMailcowHere ? "the public address of this host, IPv4 and IPv6"
        : state.HasOwnProxy ? $"{state.BrokerSubnet}{(own is null ? "" : $", and for this set-up {own}")}"
        : "172.22.1.1, or what IPV4_NETWORK in your mailcow.conf says, with .1 at the end";

    private async Task<bool> CheckAsync()
    {
        terminal.Write();
        if (files.TakeAuthority())
        {
            terminal.Write($"{SetupFiles.Authority} is there, so its certificates are trusted for mailcow from now on.");
        }

        if (files.ReadState() is { } state)
        {
            files.WriteProxy(state);
            var address = state.IsMailcowHere ? gateway : IPAddress.TryParse(state.MailcowAddress, out var given) ? given : null;
            if (state.MailcowHost.Length != 0 && address is not null && !map(state.MailcowHost, address))
            {
                terminal.Write($"Note: this check finds {state.MailcowHost} by DNS and not at {address}, because the set-up was not started with --user 0.");
            }
        }

        terminal.Write("Trying every connection…");
        if (await check() is not { } results)
        {
            return false;
        }

        foreach (var hint in results.Select(result => result.Failure).Distinct().Select(HintFor).OfType<string>())
        {
            terminal.Write($"  {hint}");
        }

        return results.All(result => result.Problem is null);
    }

    private static string? HintFor(ProbeFailure failure) => failure switch
    {
        ProbeFailure.UnknownName => "A name is not known: is it spelled right, and has it a DNS record?",
        ProbeFailure.NoConnection => "Nobody answers: is mailcow running, is the address right, and does a firewall let the containers of this host through?",
        ProbeFailure.Certificate => $"A certificate is not accepted. If an authority of your own has signed it, put its certificate into {SetupFiles.Authority} and check again.",
        ProbeFailure.KeyRefused => "mailcow refuses the API key: add the address it names to those that may use the API, tick \"Activate API\", or enter another key.",
        ProbeFailure.ClientRefused => "mailcow refuses the OAuth2 app: client ID and client secret have to belong to the same app.",
        _ => null
    };

    private async Task CorrectAsync()
    {
        terminal.Write();
        terminal.Write("Enter checks again. \"c\" takes another client ID and secret, \"k\" another API key, \"a\" asks everything again, \"s\" stops here.");
        switch (terminal.ReadLine("> ").Trim().ToLower(CultureInfo.InvariantCulture))
        {
            case "c":
                files.SetClientId(terminal.Ask(null, "Client ID of the OAuth2 app", null, SetupPatterns.ClientId()));
                AskForSecret(SetupFiles.ClientSecret, "Its client secret (not shown)");
                break;
            case "k":
                AskForSecret(SetupFiles.ApiKey, "The API key (not shown)");
                break;
            case "a":
                await AskForSettingsAsync();
                AskForSecrets();
                break;
            case "s":
                throw new SetupStoppedException("Stopped.", ExitCodes.Unavailable);
        }
    }

    private void DescribeStart()
    {
        var state = files.ReadState()!;
        terminal.Write($"""

            Everything works. Start cowlook in the directory with these files:

              docker compose up --detach --wait

            If Docker says that a pool overlaps, one of the two networks is taken: change it in .env, and the first one in config/cowlook.json too.

            """);
        terminal.Write(state.HasOwnProxy ? $"""
            Your reverse proxy has to pass {state.Host} to http://{state.Bind}:8480. For nginx on this host there is {SetupFiles.Proxy}: look at the paths of the
            certificate, copy it to /etc/nginx/conf.d/, and then: nginx -t && systemctl reload nginx
            What another proxy has to do: pass the Host header, set X-Forwarded-Proto and X-Forwarded-For itself, and not buffer.
            """ : $"""
            mailcow's nginx has to serve {state.Host}. In mailcow's directory:
              1. Add {state.Host} to ADDITIONAL_SAN in mailcow.conf, then: docker compose up -d
              2. Copy {SetupFiles.Proxy} from here to data/conf/nginx/cowlook.conf
              3. docker compose exec nginx-mailcow nginx -t && docker compose exec nginx-mailcow nginx -s reload
                 Always check before a reload, and take the file away if the check fails: mailcow's nginx would not start again with it.
            """);
        terminal.Write($"""

            Then open https://{state.Host}/ in a private window and sign in with a mailbox: an administrator of mailcow has none.
            """);
    }
}
