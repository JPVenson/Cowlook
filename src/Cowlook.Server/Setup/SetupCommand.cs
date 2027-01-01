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
/// <param name="check">Tries every connection and writes down what it has found. Null if the settings are wrong.</param>
/// <param name="image">The name this build was published under, or null.</param>
[UnsupportedOSPlatform("windows")]
internal sealed class SetupCommand(SetupFiles files, SetupTerminal terminal, ISurroundings surroundings, Func<Task<IReadOnlyList<ServiceProbe>?>> check, string? image)
{
    private const string DefaultImage = "cowlook", ClientIdAnswer = "MAILCOW_CLIENT_ID", NoNetwork = "none", UsualBridge = "172.17.0.1";

    /// <summary>The services in the order of the questions, with the variable for the answer and the port mailcow uses.</summary>
    private static readonly (MailcowService Service, string Variable, string Name, int Port)[] Services =
    [
        (MailcowService.Web, "MAILCOW_WEB", "Web server (signing in and API)", 443), (MailcowService.Dav, "MAILCOW_DAV", "Calendars and contacts (SOGo)", 443),
        (MailcowService.Imap, "MAILCOW_IMAP", "Reading mail (IMAP with TLS)", 993), (MailcowService.Smtp, "MAILCOW_SMTP", "Sending mail (SMTP with TLS)", 465),
        (MailcowService.Sieve, "MAILCOW_SIEVE", "Filters (ManageSieve)", 4190)
    ];

    /// <summary>The network with mailcow's containers, once this container is in it.</summary>
    private DockerNetwork? _joined;

    public static async Task<int> RunAsync()
    {
        // The first process of a container ends only by itself. Whoever stops here comes back to a terminal that shows what is typed.
        using var interrupted = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
        {
            context.Cancel = true;
            HiddenInput.End();
            Console.WriteLine();
            Environment.Exit(130);
        });
        var root = StartupArguments.FindRootDirectory();
        var (image, terminal, files) = (BuildInfo.Image is { } published ? $"{published}:{BuildInfo.FollowedTag}" : null, SetupTerminal.Open(), new SetupFiles(root));
        if (FindObstacle(root) is { } obstacle)
        {
            Console.Error.WriteLine($"""
                {obstacle} Start the set-up like this, with the directory of your choice before the colon:

                  docker run --rm --interactive --tty --user 0 --volume /opt/cowlook:{root} {image ?? DefaultImage} setup
                """);
            return ExitCodes.Usage;
        }

        using var surroundings = await Surroundings.LookAroundAsync();
        return await new SetupCommand(files, terminal, surroundings, () => SetupCheck.RunAsync(files, terminal.Output), image).RunToEndAsync();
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

            await AskForSecretsAsync();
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
            terminal.Write($"{stopped.Message} What is written stays.{(stopped.ExitCode == ExitCodes.Usage ? "" : " Run the same command again to go on here.")}");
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
        var networks = await surroundings.ListNetworksAsync();
        while (true)
        {
            terminal.Write();
            var mailcow = terminal.Ask("MAILCOW_HOST", "Host name of mailcow", await surroundings.FindMailcowNameAsync() is { } found && SetupPatterns.HostName().IsMatch(found) ? found : null,
                SetupPatterns.HostName(), "Press Enter to take what is in brackets.");
            var place = await surroundings.LocateAsync(mailcow);
            terminal.Write(place.IsHere ? "  mailcow answers on this host." : place.Address is null ? "  This name is not known in DNS." : $"  This name leads to {place.Address}.");
            string[] hosts = [.. terminal.Ask("COWLOOK_HOST", "Host name cowlook gets", $"webmail.{mailcow[(mailcow.IndexOf('.', StringComparison.Ordinal) + 1)..]}", SetupPatterns.HostNames(),
                "If people open cowlook under several names, separate them with commas. The first one is the one mailcow gets to know.").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Distinct()];
            if (hosts.Contains(mailcow))
            {
                throw new SetupStoppedException("cowlook needs a name of its own.", ExitCodes.Usage);
            }

            var name = terminal.Ask("MAILCOW_NAME", "Name people see for the mail server", mailcow[(mailcow.IndexOf('.', StringComparison.Ordinal) + 1)..], SetupPatterns.Name());
            var network = await ChooseNetworkAsync(networks, place);
            var (webUrl, places) = await AskForPlacesAsync(mailcow, network);

            // Only what still goes by the name of mailcow needs its address.
            var web = places.GetValueOrDefault(MailcowService.Web)?.Host ?? webUrl.Host;
            var needsAddress = Services.Any(service => (places.GetValueOrDefault(service.Service)?.Host ?? (service.Service is MailcowService.Web or MailcowService.Dav ? web : mailcow)) == mailcow);
            var address = !needsAddress || (place.IsHere && !terminal.HasAnswer("MAILCOW_ADDRESS")) ? SetupSettings.ThisHost
                : terminal.Ask("MAILCOW_ADDRESS", $"Address of mailcow, or {SetupSettings.ThisHost} if it is on this host", place.Address ?? SetupSettings.ThisHost, SetupPatterns.Address());
            var (proxy, proxyNetwork) = AskForProxy(networks, network, place, isMailcowHere: address == SetupSettings.ThisHost);
            var free = terminal.HasAnswer("COWLOOK_SUBNET") && terminal.HasAnswer("BROKER_SUBNET") ? default : await surroundings.FindFreeSubnetsAsync();
            var settings = new SetupSettings(hosts[0], mailcow, name, address,
                proxy != "mailcow" ? "127.0.0.1" : surroundings.Bridge is { } bridge ? $"{bridge}"
                    : terminal.Ask("COWLOOK_BIND", "Gateway of Docker's default bridge (docker network inspect bridge)", UsualBridge, SetupPatterns.Address()),
                terminal.Take("COWLOOK_SUBNET", free.Front, SetupPatterns.Network()), terminal.Take("BROKER_SUBNET", free.Broker, SetupPatterns.Network()),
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
                    """))
            {
                OtherHosts = hosts[1..], WebUrl = webUrl, Places = places, MailcowNetwork = network?.Name, ProxyNetwork = proxyNetwork?.Name,

                // A request from outside comes from the gateway of one of its networks, and Docker decides which one. A proxy in a container has an address of its own.
                TrustedProxies = [.. new[] { network, proxyNetwork }.OfType<DockerNetwork>().SelectMany(joined => joined.Gateways).Select(joined => $"{joined}"), .. (proxyNetwork?.Subnets ?? []).Select(subnet => $"{subnet}")]
            };
            if (settings.Subnet == settings.BrokerSubnet)
            {
                throw new SetupStoppedException("The two networks have to be different.", ExitCodes.Usage);
            }

            terminal.Write();
            terminal.Write($"cowlook will be {string.Join(" and ", hosts.Select(host => $"https://{host}/"))}, reached at {(proxyNetwork is null ? $"{settings.Bind}:8480" : $"cowlook:8080 in the network {proxyNetwork.Name}")}. It finds mailcow {DescribeMailcow(settings)}.");
            if (!terminal.HasAsked || terminal.Confirm(null, "Write this into .env and config/cowlook.json (\"no\" asks again)"))
            {
                files.WriteSettings(settings);
                return;
            }
        }
    }

    private static string DescribeMailcow(SetupSettings settings) => settings.MailcowNetwork is { } network ? $"by the names of its containers in the network {network}"
        : settings.Places.Count != 0 ? "at the places above" : settings.MailcowAddress == SetupSettings.ThisHost ? "on this host" : $"at {settings.MailcowAddress}";

    /// <summary>Whether cowlook joins a network with mailcow's containers.</summary>
    private async Task<DockerNetwork?> ChooseNetworkAsync(IReadOnlyList<DockerNetwork> networks, MailcowPlace place)
    {
        if (!terminal.HasAnswer("MAILCOW_NETWORK"))
        {
            if (terminal.IsUnattended)
            {
                return null;
            }

            if (networks.Count == 0)
            {
                terminal.Write(surroundings.SeesDocker ? "  Docker has no networks here but its own." : $"""
                      cowlook can also join a Docker network with mailcow's containers and reach them by their names. For that, start the set-up in that
                      network with "--network <its name>", or let it look for networks and names itself with "--volume {DockerEngine.Socket}:{DockerEngine.Socket}".
                    """);
                return null;
            }

            terminal.Write();
            terminal.Write(surroundings.SeesDocker ? "Docker networks on this host:" : "This container is in the network:");
            foreach (var network in networks)
            {
                terminal.Write($"  {network.Name}  {string.Join(", ", network.Subnets)}{(network.HasMailcow ? "  with mailcow's containers" : "")}{(network.HasProxy ? "  with your reverse proxy" : "")}");
            }
        }

        // Whoever has started this container in a network means that one. Otherwise the ports of the host are the way that needs nothing of mailcow's inside.
        var proposal = networks.FirstOrDefault(network => network.IsAttached) ?? (place.IsHere ? null : networks.FirstOrDefault(network => network.HasMailcow));
        var wanted = terminal.Ask("MAILCOW_NETWORK", $"Docker network cowlook joins to reach mailcow, or \"{NoNetwork}\"", proposal?.Name ?? NoNetwork, SetupPatterns.DockerNetwork(),
            $"In such a network cowlook reaches mailcow's containers by their names. With \"{NoNetwork}\" it uses the ports mailcow has opened.");
        if (wanted == NoNetwork)
        {
            return null;
        }

        var joined = await JoinAsync(wanted);
        if (await surroundings.HasDockerControlAsync(wanted))
        {
            terminal.Write($"""
                Note: in {wanted} mailcow's "dockerapi" does what anybody there tells it, without a password, and it steers Docker. Whoever broke
                into cowlook could go on from there. A network with only nginx, dovecot and postfix of mailcow avoids that, see the operator's guide.
                """);
        }

        return joined;
    }

    /// <exception cref="SetupStoppedException">This container cannot get there, so nobody could find out whether it works.</exception>
    private async Task<DockerNetwork> JoinAsync(string network)
    {
        var (joined, refusal) = await surroundings.JoinAsync(network);
        if (joined is not null)
        {
            return joined;
        }

        var reason = refusal is not null ? $"Docker does not let this container join the network \"{network}\": {refusal.TrimEnd('.')}."
            : surroundings.SeesDocker ? throw new SetupStoppedException($"Docker has no network \"{network}\".", ExitCodes.Usage)
            : $"This container is not in the network \"{network}\", so it cannot try the names there.";
        throw new SetupStoppedException($"""
            {reason} Start it in that network:

              docker run --rm --interactive --tty --user 0 --network {network} --volume /opt/cowlook:{files.RootDirectory} {(surroundings.SeesDocker ? $"--volume {DockerEngine.Socket}:{DockerEngine.Socket} " : "")}{image ?? DefaultImage} setup

            """, ExitCodes.Usage);
    }

    /// <summary>Where each service is. It asks for them one by one only if somebody wants that.</summary>
    /// <returns>Where browsers find mailcow, and the services that are not where its name leads.</returns>
    private async Task<(Uri WebUrl, IReadOnlyDictionary<MailcowService, ServicePlace> Places)> AskForPlacesAsync(string mailcow, DockerNetwork? network)
    {
        var found = network is null ? new Dictionary<MailcowService, ServicePlace>() : await surroundings.FindServicesAsync(network.Name, mailcow);
        var isGiven = terminal.HasAnswer("MAILCOW_URL") || Services.Any(service => terminal.HasAnswer(service.Variable));
        var asks = false;
        if (!isGiven && !terminal.IsUnattended)
        {
            terminal.Write();
            terminal.Write("Where cowlook reaches mailcow:");
            foreach (var (service, _, name, port) in Services)
            {
                terminal.Write($"  {name,-34}{found.GetValueOrDefault(service) ?? new(mailcow, port)}{(network is not null && !found.ContainsKey(service) ? "  (nothing found in the network)" : "")}");
            }

            asks = !terminal.Confirm(null, "Is that right (\"no\" asks for each of them)");
        }

        var webUrl = new Uri($"https://{mailcow}/");
        if (asks || terminal.HasAnswer("MAILCOW_URL"))
        {
            webUrl = new(terminal.Ask("MAILCOW_URL", "Address of mailcow's pages in a browser", webUrl.AbsoluteUri, SetupPatterns.WebAddress(), "For each service: a name with or without a port, for example imap.example.org or dovecot-mailcow:993."));
        }

        var places = new Dictionary<MailcowService, ServicePlace>();
        foreach (var (service, variable, name, port) in Services)
        {
            var isWeb = service is MailcowService.Web or MailcowService.Dav;
            var usual = isWeb ? new(webUrl.Host, webUrl.Port) : new ServicePlace(mailcow, port);

            // Calendars are where the web server is, unless somebody says otherwise.
            var likely = service == MailcowService.Dav ? places.GetValueOrDefault(MailcowService.Web) ?? usual : found.GetValueOrDefault(service) ?? usual;
            var place = asks || terminal.HasAnswer(variable) ? ServicePlace.Parse(terminal.Ask(variable, name, $"{likely}", SetupPatterns.Service()), likely.Port) : likely;
            if (service == MailcowService.Dav ? $"{place}" != $"{likely}" : place != usual)
            {
                places[service] = place with { ServerName = await FindServerNameAsync(service, place, usual.Host, mailcow) };
            }
        }

        return (webUrl, places);
    }

    /// <summary>Which name the certificate carries, if it is not the one cowlook expects there anyway.</summary>
    private async Task<string?> FindServerNameAsync(MailcowService service, ServicePlace place, string expected, string mailcow)
    {
        string[] names = [.. new[] { expected, mailcow, place.Host }.Where(name => !IPAddress.TryParse(name, out _)).Distinct(StringComparer.OrdinalIgnoreCase)];
        return await surroundings.FindServerNameAsync(place, isSieve: service == MailcowService.Sieve, names) is { } shown && !shown.Equals(expected, StringComparison.OrdinalIgnoreCase) ? shown : null;
    }

    /// <summary>Who takes the connections of browsers.</summary>
    /// <returns>One of "own", "mailcow" and "container", and the network of the last one.</returns>
    private (string Kind, DockerNetwork? Network) AskForProxy(IReadOnlyList<DockerNetwork> networks, DockerNetwork? joined, MailcowPlace place, bool isMailcowHere)
    {
        // With mailcow somewhere else its nginx cannot be the one of this host.
        var found = terminal.IsUnattended ? null : networks.FirstOrDefault(network => network.HasProxy);
        var kind = !isMailcowHere && terminal.HasAnswer("COWLOOK_PROXY") && terminal.Take("COWLOOK_PROXY", "", SetupPatterns.Proxy()) != "container" ? "own"
            : !isMailcowHere && !terminal.HasAnswer("COWLOOK_PROXY") && terminal.IsUnattended ? "own"
            : terminal.Ask("COWLOOK_PROXY", "Reverse proxy", found is not null ? "container" : isMailcowHere && place.ServesPages ? "mailcow" : "own", isMailcowHere ? SetupPatterns.Proxy() : SetupPatterns.ProxyWithoutMailcow(),
                $"Who takes the connections of browsers on port 443: \"own\" is a reverse proxy of yours on this host, \"container\" is one in a Docker container{(isMailcowHere ? ", \"mailcow\" is mailcow's nginx" : "")}.");
        if (kind != "container")
        {
            return (kind, null);
        }

        var name = terminal.Ask("PROXY_NETWORK", "Docker network your reverse proxy is in", found?.Name ?? joined?.Name ?? (networks.Count == 1 ? networks[0].Name : null), SetupPatterns.DockerNetwork(),
            "cowlook joins its network, and the proxy finds it there at http://cowlook:8080.");
        if (networks.FirstOrDefault(network => network.Name == name) is { } known)
        {
            return (kind, known);
        }

        if (surroundings.SeesDocker)
        {
            throw new SetupStoppedException($"Docker has no network \"{name}\".", ExitCodes.Usage);
        }

        var subnet = IPNetwork.TryParse(terminal.Ask("PROXY_SUBNET", $"Its subnet (docker network inspect {name})", null, SetupPatterns.Subnet()), out var given) ? given
            : throw new SetupStoppedException("This is no subnet.", ExitCodes.Usage);
        return (kind, new(name, [subnet], [], HasMailcow: false, IsAttached: false));
    }

    /// <summary>What mailcow gives out. It is asked for only if it is missing.</summary>
    private async Task AskForSecretsAsync()
    {
        if (files.ReadState() is not { } state)
        {
            // The check says what is wrong with the settings.
            return;
        }

        if (state.MailcowNetwork is { } network)
        {
            _joined = await JoinAsync(network);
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

            In mailcow's administration, {state.WebUrl}admin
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
    private string DescribeCallers(SetupState state) => state is { MailcowNetwork: { } network, IsWebElsewhere: true }
            ? _joined is { Subnets: [_, ..] subnets } ? $"{string.Join(", ", subnets)}, which is the network {network}" : $"the subnet of the network {network}"
        : !state.IsMailcowHere ? "the public address of this host, IPv4 and IPv6"
        : state.HasOwnProxy ? $"{state.BrokerSubnet}{(surroundings.Own is null ? "" : $", and for this set-up {surroundings.Own}")}"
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
            if (!files.WriteNetworks(state))
            {
                terminal.Write($"Note: your compose.override.yaml stays. Take over into it what is in {SetupFiles.Networks}, or cowlook is not in the networks of .env.");
            }

            var address = state.IsMailcowHere ? surroundings.Gateway : IPAddress.TryParse(state.MailcowAddress, out var given) ? given : null;
            if (state.MailcowHost.Length != 0 && address is not null && !surroundings.Map(state.MailcowHost, address))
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

        if (results.Any(result => result.Failure == ProbeFailure.NoConnection) && files.ReadState() is { MailcowNetwork: null })
        {
            terminal.Write($"""
                  If mailcow is on this host, a firewall such as ufw often keeps containers away from its ports. cowlook does not need them in a Docker
                  network with mailcow's containers. {(surroundings.SeesDocker ? "\"a\" asks for one." : $"To choose one, start the set-up with \"--volume {DockerEngine.Socket}:{DockerEngine.Socket}\" and answer \"a\" here.")}
                """);
        }

        return results.All(result => result.Problem is null);
    }

    private static string? HintFor(ProbeFailure failure) => failure switch
    {
        ProbeFailure.UnknownName => "A name is not known: is it spelled right, and has it a DNS record? The name of a container is known only in its Docker network.",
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
                await AskForSecretsAsync();
                break;
            case "s":
                throw new SetupStoppedException("Stopped.", ExitCodes.Unavailable);
        }
    }

    private void DescribeStart()
    {
        var state = files.ReadState()!;
        terminal.Write();
        terminal.Write(terminal.HasAnswer("COWLOOK_STARTS") ? "Everything works. cowlook starts in a moment." : """
            Everything works. Start cowlook in the directory with these files:

              docker compose up --detach --wait

            If Docker says that a pool overlaps, one of the two networks is taken: change it in .env, and the first one in config/cowlook.json too.
            """);
        if (state.MailcowNetwork is { } network)
        {
            terminal.Write($"""

                cowlook joins the network {network}. If it is made anew while cowlook is stopped, only "docker compose up" finds the new one, and
                "docker compose start" does not. With an old Docker this helps in every case:

                  docker compose up --detach --wait --force-recreate
                """);
        }

        terminal.Write();
        var names = string.Join(" and ", state.Hosts);
        terminal.Write(state.ProxyNetwork is { } proxyNetwork ? $"""
            Your reverse proxy has to pass {names} to {state.Target}, in the network {proxyNetwork}. For nginx there is an example: {SetupFiles.Proxy}
            What another proxy has to do: pass the Host header, set X-Forwarded-Proto and X-Forwarded-For itself, and not buffer.
            """ : state.HasOwnProxy ? $"""
            Your reverse proxy has to pass {names} to {state.Target}. For nginx on this host there is {SetupFiles.Proxy}: look at the paths of the
            certificate, copy it to /etc/nginx/conf.d/, and then: nginx -t && systemctl reload nginx
            What another proxy has to do: pass the Host header, set X-Forwarded-Proto and X-Forwarded-For itself, and not buffer.
            """ : $"""
            mailcow's nginx has to serve {names}. In mailcow's directory:
              1. Add {string.Join(",", state.Hosts)} to ADDITIONAL_SAN in mailcow.conf, then: docker compose up -d
              2. Copy {SetupFiles.Proxy} from here to data/conf/nginx/cowlook.conf
              3. docker compose exec nginx-mailcow nginx -t && docker compose exec nginx-mailcow nginx -s reload
                 Always check before a reload, and take the file away if the check fails: mailcow's nginx would not start again with it.
            """);
        terminal.Write($"""

            Then open https://{state.Host}/ in a private window and sign in with a mailbox: an administrator of mailcow has none.

            If people move here from SOGo: copy {SetupFiles.SogoSettings} to data/conf/nginx/ in mailcow's directory and reload its nginx. Then they
            take over signatures and filters with one click. What it opens is written in the file.
            """);
    }
}
