using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Cowlook.Server.Configuration;

namespace Cowlook.Server.Setup;

/// <summary>
/// The files of an installation as <c>deploy/compose</c> has them: they are part of the program, so the image alone is enough. Secrets and
/// settings that are there are never overwritten without a question.
/// </summary>
/// <param name="root">The directory of the operator, as this process sees it.</param>
/// <param name="installedAt">Where the containers will see it.</param>
[UnsupportedOSPlatform("windows")]
internal sealed partial class SetupFiles(string root, string installedAt = "/opt/cowlook")
{
    /// <summary>Users of the images: cowlook's own, and the one of PostgreSQL.</summary>
    private const int Server = 1654, Database = 999, Root = 0;

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode GroupReads = OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
    private const UnixFileMode EverybodyReads = GroupReads | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private const UnixFileMode PlainFile = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;

    private const int MostHosts = 20;
    private const string Settings = "config/cowlook.json", Addresses = ".env", Compose = "compose.yaml", Override = "compose.override.yaml", ExampleHost = "mail.example.org", ExampleClient = "the-client-id-of-mailcow";
    private const string BackEnds = "Cowlook:BackEnds", ClientIdKey = "OAuth2:ClientId";
    private const string MailcowNetwork = "MAILCOW_NETWORK", ProxyNetwork = "PROXY_NETWORK";
    private const string DatabasePassword = "secrets/server/db.password", ServerToken = "secrets/server/broker.token", BrokerToken = "secrets/broker/broker.token";

    public const string ClientSecret = "secrets/broker/mailcow-oauth.secret", ApiKey = "secrets/broker/mailcow-api.key", Authority = "config/ca.pem", Proxy = "proxy/cowlook.conf";

    /// <summary>For mailcow's nginx, if the operator wants people to take over their settings from SOGo with one click.</summary>
    public const string SogoSettings = "proxy/site.cowlook-sogo.custom";

    /// <summary>The networks for whoever has an override of their own.</summary>
    public const string Networks = "compose.networks.yaml";

    /// <summary>Stands at the beginning of what the set-up has written and may write again.</summary>
    private const string OwnMark = "# Written by the set-up of cowlook";

    public string RootDirectory => root;

    /// <summary>Directories with their owners, the passwords between the containers, and the files nobody has to change.</summary>
    /// <returns>What the operator should know.</returns>
    public IReadOnlyList<string> Prepare()
    {
        foreach (var name in new[] { "keys", "data", "broker" })
        {
            CreateDirectory(name, Server, OwnerOnly);
        }

        CreateDirectory("backup", Server, GroupReads);
        foreach (var name in new[] { "config", "secrets", "secrets/server", "secrets/broker" })
        {
            CreateDirectory(name, Root, GroupReads);
        }

        foreach (var name in new[] { "bin", "init", "proxy" })
        {
            CreateDirectory(name, Root, EverybodyReads, group: Root);
        }

        // The database reads its password as another user. Without the right to give files away the directory has to protect it.
        Keep(DatabasePassword, CreateSecret, Database, NativeFiles.IsRoot ? UnixFileMode.UserRead | UnixFileMode.GroupRead : PlainFile);
        Keep(ServerToken, CreateSecret, Root, PrivateFile);
        Keep(BrokerToken, () => Read(ServerToken)!, Root, PrivateFile);

        Write("init/10-cowlook.sql", ReadTemplate("init/10-cowlook.sql"), Root, PlainFile, Root);
        Write(SogoSettings, ReadTemplate(SogoSettings), Root, PlainFile, Root);
        foreach (var name in new[] { "bin/cowlook-backup", "bin/cowlook-restore" })
        {
            Write(name, ReadTemplate(name), Root, EverybodyReads, Root);
        }

        var compose = ReadTemplate(Compose);
        if (Read(Compose) is not { } present || present == compose)
        {
            Write(Compose, compose, Root, PlainFile, Root);
            File.Delete(PathOf($"{Compose}.new"));
            return [];
        }

        Write($"{Compose}.new", compose, Root, PlainFile, Root);
        return [$"Your {Compose} differs from the one of this version and stays. The other one is {Compose}.new."];
    }

    /// <summary>Whether somebody has answered already, here or in an editor.</summary>
    /// <exception cref="SetupStoppedException">One of the two files is filled in and the other is not. They have to fit together.</exception>
    public bool HasSettings()
    {
        var (hasAddresses, hasSettings) = (IsFilledIn(Addresses), IsFilledIn(Settings));
        return hasAddresses == hasSettings ? hasSettings : throw new SetupStoppedException(
            $"{(hasSettings ? Settings : Addresses)} is filled in and {(hasSettings ? Addresses : Settings)} is not. Fill it in too, or move the other one away to be asked.", ExitCodes.InvalidConfiguration);
    }

    public void WriteSettings(SetupSettings settings)
    {
        var addresses = ReadTemplate("env.example").Replace("@IMAGE@", settings.Image, StringComparison.Ordinal);
        foreach (var (name, value) in new[]
        {
            ("COWLOOK_BIND", settings.Bind), ("MAILCOW_HOST", settings.MailcowHost), ("MAILCOW_ADDRESS", settings.MailcowAddress), ("COWLOOK_SUBNET", settings.Subnet), ("BROKER_SUBNET", settings.BrokerSubnet),
            (MailcowNetwork, settings.MailcowNetwork ?? ""), (ProxyNetwork, settings.ProxyNetwork ?? "")
        })
        {
            addresses = Regex.Replace(addresses, $"(?m)^{name}=.*$", $"{name}={value}");
        }

        // The template is replaced piece by piece, so that its comments stay.
        var text = ReadTemplate("cowlook.json.example")
            .Replace("\"https://webmail.example.org/\",", settings.OtherHosts.Count == 0 ? $"\"https://{settings.Host}/\","
                : $"\"https://{settings.Host}/\",\n      \"AdditionalUrls\": [ {string.Join(", ", settings.OtherHosts.Select(host => $"\"https://{host}/\""))} ],", StringComparison.Ordinal)
            .Replace("\"172.30.0.1\"", string.Join(", ", settings.TrustedProxies.Prepend(GatewayOf(settings.Subnet)).Distinct().Select(proxy => $"\"{proxy}\"")), StringComparison.Ordinal)
            .Replace($"\"{ExampleHost}\"", $"\"{settings.MailcowHost}\"", StringComparison.Ordinal)
            .Replace("\"Example Mail\"", $"\"{JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(settings.MailcowName)}\"", StringComparison.Ordinal);
        foreach (var line in DescribePlaces(settings))
        {
            text = text.Replace("\"OAuth2\": {", $"{line},\n        \"OAuth2\": {{", StringComparison.Ordinal);
        }

        text = settings.LooksForVersions ? text : text.Replace("\"Hosting\": {", "\"Updates\": { \"Check\": false },\n    \"Hosting\": {", StringComparison.Ordinal);
        text = settings.OffersSpamFilter ? text.Replace("\"OAuth2\": {", "\"SpamFilter\": { \"Enabled\": true },\n        \"OAuth2\": {", StringComparison.Ordinal) : text;
        text = settings.OffersTemporaryAddresses ? text.Replace("\"OAuth2\": {", "\"TemporaryAddresses\": { \"Enabled\": true },\n        \"OAuth2\": {", StringComparison.Ordinal) : text;
        text = settings.ShowsQuarantine ? text.Replace("\"OAuth2\": {", "\"Quarantine\": { \"Enabled\": true },\n        \"OAuth2\": {", StringComparison.Ordinal) : text;

        Write(Addresses, addresses, Root, PlainFile, Root);
        Write(Settings, text, Root, PrivateFile);
    }

    /// <returns>Null if the file with the settings cannot be read or names no mailcow. The check then says what is wrong with it.</returns>
    public SetupState? ReadState()
    {
        if (FindMailcow() is not var (file, own) || !Uri.TryCreate(ValueOf(file, "Cowlook:Hosting:PublicUrl"), UriKind.Absolute, out var address))
        {
            return null;
        }

        var hostname = ValueOf(file, $"{BackEnds}:{own}:Hostname") is { Length: > 0 } named ? named : AddressOf("MAILCOW_HOST") ?? "";
        return new(address.Authority, Uri.TryCreate(ValueOf(file, $"{BackEnds}:{own}:WebUrl"), UriKind.Absolute, out var web) ? web : new($"https://{(hostname.Length == 0 ? ExampleHost : hostname)}/"),
            AddressOf("MAILCOW_HOST") ?? "", AddressOf("MAILCOW_ADDRESS") ?? SetupSettings.ThisHost, AddressOf("COWLOOK_BIND") ?? "127.0.0.1", AddressOf("BROKER_SUBNET") ?? "",
            own, ValueOf(file, $"{BackEnds}:{own}:{ClientIdKey}") is { Length: > 0 } client && client != ExampleClient,
            AddressOf(MailcowNetwork) is { Length: > 0 } mailcowNetwork ? mailcowNetwork : null, AddressOf(ProxyNetwork) is { Length: > 0 } proxyNetwork ? proxyNetwork : null,
            ValueOf(file, $"{BackEnds}:{own}:Web:Host").Length != 0)
        {
            OtherHosts = [.. Enumerable.Range(0, MostHosts).Select(index => ValueOf(file, $"Cowlook:Hosting:AdditionalUrls:{index}")).TakeWhile(text => text.Length != 0)
                .Select(text => Uri.TryCreate(text, UriKind.Absolute, out var other) ? other.Authority : null).OfType<string>()]
        };
    }

    /// <summary>
    /// Compose reads this file beside its main one. It is made of <c>.env</c> every time, like the file for the proxy, and goes with the last network.
    /// </summary>
    /// <returns>False if the operator has an override of their own. The networks then lie beside it.</returns>
    public bool WriteNetworks(SetupState state)
    {
        var isFree = Read(Override) is not { } present || present.StartsWith(OwnMark, StringComparison.Ordinal);
        File.Delete(PathOf(Networks));
        if (state is { MailcowNetwork: null, ProxyNetwork: null })
        {
            if (isFree)
            {
                File.Delete(PathOf(Override));
            }

            return true;
        }

        Write(isFree ? Override : Networks, DescribeNetworks(state), Root, PlainFile, Root);
        return isFree;
    }

    /// <summary>Only the one of mailcow. Other servers can have one as well.</summary>
    public void SetClientId(string id)
    {
        if (FindMailcow() is not var (file, own) || !ChangeLine(file.FindLine($"{BackEnds}:{own}:{ClientIdKey}"), line => ClientId().Replace(line, $"${{1}}{id}${{2}}", 1)))
        {
            throw new SetupStoppedException($"{Settings} has no line \"ClientId\" for mailcow.", ExitCodes.InvalidConfiguration);
        }
    }

    public void SetSecret(string name, string secret) => Write(name, secret, Root, PrivateFile);

    public bool Has(string name) => new FileInfo(PathOf(name)) is { Exists: true, Length: > 0 };

    /// <summary>Names the certificate of the operator's own authority in the settings, if there is one and nobody has done so.</summary>
    /// <returns>Whether it is named now and was not before.</returns>
    public bool TakeAuthority()
    {
        if (!Has(Authority) || FindMailcow() is not var (file, own) || file.FindLine($"{BackEnds}:{own}:Tls") is not null)
        {
            return false;
        }

        // The server reads it as another user.
        Give(PathOf(Authority), Root, PrivateFile);
        return ChangeLine(file.FindLine($"{BackEnds}:{own}:Type"), line => MailcowType().Replace(line, $"\"Tls\": {{ \"TrustAnchorFile\": \"{installedAt}/{Authority}\" }},\n        $0", 1));
    }

    /// <summary>It is made of the settings every time, so it fits them after a change by hand.</summary>
    public void WriteProxy(SetupState state) => Write(Proxy, ReadTemplate(state.HasOwnProxy ? "proxy/own.conf.example" : "proxy/mailcow.conf.example")
        .Replace("server_name @HOST@;", $"server_name {string.Join(' ', state.Hosts)};", StringComparison.Ordinal).Replace("@HOST@", state.Host, StringComparison.Ordinal).Replace("http://@BIND@:8480", state.Target, StringComparison.Ordinal), Root, PlainFile, Root);

    /// <summary>Shows the installation as the container of one process sees it, which has only its own secrets.</summary>
    /// <returns>A directory with links. It has to be deleted.</returns>
    public DirectoryInfo CreateView(ConfigurationProcess process)
    {
        var view = Directory.CreateTempSubdirectory("cowlook-");
        foreach (var (name, target) in new[] { ("config", "config"), ("keys", "keys"), ("data", "data"), ("broker", "broker"), ("secrets", process == ConfigurationProcess.Broker ? "secrets/broker" : "secrets/server") })
        {
            Directory.CreateSymbolicLink(Path.Combine(view.FullName, name), PathOf(target));
        }

        return view;
    }

    /// <summary>The lines of the settings for services with a place of their own.</summary>
    private static IEnumerable<string> DescribePlaces(SetupSettings settings)
    {
        if (settings.WebUrl != new Uri($"https://{settings.MailcowHost}/"))
        {
            yield return $"\"WebUrl\": \"{settings.WebUrl.AbsoluteUri}\"";
        }

        foreach (var (service, place) in settings.Places.OrderBy(entry => entry.Key))
        {
            yield return $"\"{service}\": {{ \"Host\": \"{place.Host}\", \"Port\": {place.Port}{(place.ServerName is null ? "" : $", \"ServerName\": \"{place.ServerName}\"")} }}";
        }
    }

    /// <summary>The broker needs mailcow only, and nobody needs the broker. One network for both purposes is joined once.</summary>
    private static string DescribeNetworks(SetupState state)
    {
        var isOne = state.MailcowNetwork == state.ProxyNetwork;
        var hasMailcow = state.MailcowNetwork is not null;
        var hasProxy = state.ProxyNetwork is not null && !isOne;
        var text = new StringBuilder($"{OwnMark}, which writes it anew at every run: the Docker networks named in .env. Your own changes belong into compose.yaml.\nservices:\n  cowlook:\n    networks:\n");
        text.Append(hasMailcow ? "      mailcow:\n" : "").Append(hasProxy ? "      proxy:\n" : "");
        text.Append(hasMailcow ? "  cowlook-broker:\n    networks:\n      mailcow:\n" : "").Append("networks:\n");
        foreach (var (name, variable) in new[] { ("mailcow", hasMailcow ? MailcowNetwork : null), ("proxy", hasProxy ? ProxyNetwork : null) }.Where(network => network.Item2 is not null))
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"  {name}:\n    name: \"${{{variable}:?see .env}}\"\n    external: true\n");
        }

        return text.ToString();
    }

    private static string ValueOf(InstallationFile file, string key) => file.TryGet(key, out var value) ? value ?? "" : "";

    private static string GatewayOf(string network) => $"{network[..network.LastIndexOf('.')]}.1";

    private static string CreateSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static string ReadTemplate(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"setup/{name}") ?? throw new InvalidOperationException($"The build has no {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private bool IsFilledIn(string name) => Read(name) is { } text && !text.Contains(ExampleHost, StringComparison.Ordinal);

    private string? AddressOf(string name) => Read(Addresses)?.Split('\n').LastOrDefault(line => line.StartsWith($"{name}=", StringComparison.Ordinal))?[(name.Length + 1)..].Trim();

    /// <returns>The settings and the id of mailcow in them, or null.</returns>
    private (InstallationFile File, string Id)? FindMailcow() =>
        InstallationFile.Read(PathOf(Settings), []) is { } file && file.GetChildKeys([], BackEnds).Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(id => ValueOf(file, $"{BackEnds}:{id}:Type").Equals("mailcow", StringComparison.OrdinalIgnoreCase)) is { } own ? (file, own) : null;

    /// <returns>Whether there was something to change.</returns>
    private bool ChangeLine(int? number, Func<string, string> change)
    {
        var lines = Read(Settings)!.Split('\n');
        if (number is not { } known || change(lines[known - 1]) is not { } changed || changed == lines[known - 1])
        {
            return false;
        }

        lines[known - 1] = changed;
        Write(Settings, string.Join('\n', lines), Root, PrivateFile);
        return true;
    }

    private string PathOf(string name) => Path.Combine(root, name);

    /// <returns>Null if there is nothing in it.</returns>
    private string? Read(string name) => Has(name) ? File.ReadAllText(PathOf(name), Encoding.UTF8) : null;

    private void Keep(string name, Func<string> create, int owner, UnixFileMode mode)
    {
        if (!Has(name))
        {
            Write(name, create(), owner, mode);
        }
    }

    /// <summary>The file is there completely or not at all, and nobody else can read it on the way.</summary>
    private void Write(string name, string text, int owner, UnixFileMode mode, int group = Server)
    {
        var (path, next) = (PathOf(name), PathOf($"{name}.next"));
        File.Delete(next);
        using (var stream = new FileStream(next, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
        {
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        Give(next, owner, mode, group);
        File.Move(next, path, overwrite: true);
    }

    private void CreateDirectory(string name, int owner, UnixFileMode mode, int group = Server)
    {
        Directory.CreateDirectory(PathOf(name));
        Give(PathOf(name), owner, mode, group);
    }

    private static void Give(string path, int owner, UnixFileMode mode, int group = Server)
    {
        if (NativeFiles.IsRoot)
        {
            NativeFiles.GiveTo(path, owner, group);
        }

        File.SetUnixFileMode(path, mode);
    }

    [GeneratedRegex("\"Type\"\\s*:\\s*\"mailcow\"", RegexOptions.IgnoreCase)]
    private static partial Regex MailcowType();

    [GeneratedRegex("(\"ClientId\"\\s*:\\s*\")[^\"]*(\")", RegexOptions.IgnoreCase)]
    private static partial Regex ClientId();
}
