using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;

namespace Cowlook.Providers.Mailcow.Api;

/// <remarks>
/// mailcow answers failures with status 200 as well, so the body decides. Status 401 counts there as a failed login:
/// after one of them nothing is sent until the file of the key has changed.
/// </remarks>
internal sealed class MailcowApi(HttpClient http, BackEndOptions backEnd) : IMailcowApi
{
    private const int HoursPerDay = 24;
    private readonly SecretFileReader _key = new(backEnd.Mailcow.ApiKeyFile);
    private int _refusedVersion;

    public async Task<MailcowMailbox?> FindMailboxAsync(string address, CancellationToken cancellationToken)
    {
        var answer = await GetAsync($"get/mailbox/{Uri.EscapeDataString(address)}", cancellationToken);
        if (answer is not JsonObject mailbox || Text(mailbox, "username") is not { } username)
        {
            return null;
        }

        var attributes = mailbox["attributes"] as JsonObject ?? throw Unexpected("get/mailbox");
        return new(
            username.ToLowerInvariant(),
            Text(mailbox, "domain") ?? throw Unexpected("get/mailbox"),
            Text(mailbox, "name"),
            IsActive: Number(mailbox, "active_int") == 1,
            IsShared: Number(attributes, "shared") == 1,
            MustChangePassword: Number(attributes, "force_pw_update") == 1,
            Text(mailbox, "created") ?? throw Unexpected("get/mailbox"),
            Text(mailbox, "authsource") is null or "mailcow" ? Text(attributes, "passwd_update") : null,
            [.. Items(mailbox["sender_acl"]).Select(item => (string?)item).OfType<string>()]);
    }

    public async Task<IReadOnlyList<string>> ListMailboxesAsync(CancellationToken cancellationToken) =>
        [.. Items(await GetAsync("get/mailbox/reduced", cancellationToken)).OfType<JsonObject>().Select(mailbox => Text(mailbox, "username")?.ToLowerInvariant()).OfType<string>()];

    public async Task<bool> IsDomainActiveAsync(string domain, CancellationToken cancellationToken) =>
        await GetAsync($"get/domain/{Uri.EscapeDataString(domain)}", cancellationToken) is JsonObject found
        && Number(found, "active_int") == 1;

    public Task CheckWriteAccessAsync(CancellationToken cancellationToken) =>
        SendAsync(new(HttpMethod.Post, "api/v1/delete/app-passwd") { Content = JsonContent.Create(new JsonArray()) }, cancellationToken);

    public async Task<PasswordPolicy> GetPasswordPolicyAsync(CancellationToken cancellationToken) =>
        new((int)(await GetAsync("get/passwordpolicy", cancellationToken) is JsonObject policy ? Number(policy, "length") ?? 0 : 0));

    public Task AddAppPasswordAsync(string mailbox, string name, string password, CancellationToken cancellationToken) =>
        PostAsync("add/app-passwd", new JsonObject
        {
            ["active"] = 1,
            ["username"] = mailbox,
            ["app_name"] = name,
            ["app_passwd"] = password,
            ["app_passwd2"] = password,
            ["protocols"] = new JsonArray("imap_access", "smtp_access", "sieve_access", "dav_access")
        }, cancellationToken);

    public async Task<IReadOnlyList<AppPasswordEntry>> ListAppPasswordsAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. Items(await GetAsync($"get/app-passwd/all/{Uri.EscapeDataString(mailbox)}", cancellationToken)).OfType<JsonObject>()
            .Select(entry => new AppPasswordEntry(
                (int)(Number(entry, "id") ?? throw Unexpected("get/app-passwd")), Text(entry, "name") ?? "", Number(entry, "active") == 1))];

    public Task DeleteAppPasswordAsync(int id, CancellationToken cancellationToken) =>
        PostAsync("delete/app-passwd", new JsonArray(id.ToString(CultureInfo.InvariantCulture)), cancellationToken);

    public async Task<IReadOnlyList<MailcowQuarantineItem>> ListQuarantineAsync(CancellationToken cancellationToken) =>
        [.. Items(await GetAsync("get/quarantine/all", cancellationToken)).OfType<JsonObject>().Where(item => Number(item, "id") is not null && Text(item, "rcpt") is not null)
            .Select(item => new MailcowQuarantineItem(Text(item, "rcpt")!.ToLowerInvariant(), new(
                (int)Number(item, "id")!.Value, Text(item, "sender") is { } sender && sender != "unknown" ? sender : null, Text(item, "subject"), DateTimeOffset.FromUnixTimeSeconds(Number(item, "created") ?? 0),
                double.TryParse(Text(item, "score"), NumberStyles.Float, CultureInfo.InvariantCulture, out var score) ? score : 0,
                IsRejected: Text(item, "action") != "add header", HasVirus: Number(item, "virus_flag") > 0)))];

    public async Task<byte[]?> ReadQuarantinedAsync(int id, CancellationToken cancellationToken)
    {
        try
        {
            return await SendAsync(new(HttpMethod.Get, $"api/v1/get/quarantine/{id}"), cancellationToken) is JsonObject item && Text(item, "msg") is { } message ? Encoding.UTF8.GetBytes(message) : null;
        }
        catch (MailcowUnavailableException exception) when (exception.InnerException is HttpRequestException { HttpRequestError: HttpRequestError.ConfigurationLimitExceeded })
        {
            // Larger than the client takes. It can still be released and deleted.
            return null;
        }
    }

    public async Task ReleaseQuarantinedAsync(int id, CancellationToken cancellationToken)
    {
        // What the spam filter says about learning comes in the same answer, and its refusal changes nothing about the delivery.
        var answer = await SendAsync(new(HttpMethod.Post, "api/v1/edit/qitem")
        {
            Content = JsonContent.Create(new JsonObject { ["items"] = new JsonArray(id.ToString(CultureInfo.InvariantCulture)), ["attr"] = new JsonObject { ["action"] = "release" } })
        }, cancellationToken);
        if (!Items(answer).OfType<JsonObject>().Any(entry => Text(entry, "type") == "success" && entry["msg"] is JsonArray { Count: > 0 } words && words[0]?.ToString() == "item_released"))
        {
            throw new MailcowUnavailableException("mailcow did not release the message.");
        }
    }

    public Task DeleteQuarantinedAsync(int id, CancellationToken cancellationToken) =>
        PostAsync("delete/qitem", new JsonArray(id.ToString(CultureInfo.InvariantCulture)), cancellationToken);

    public async Task<IReadOnlyList<TemporaryAddress>> ListTemporaryAddressesAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. Items(await GetAsync($"get/time_limited_aliases/{Uri.EscapeDataString(mailbox)}", cancellationToken)).OfType<JsonObject>()
            .Where(entry => Text(entry, "address") is not null && mailbox.Equals(Text(entry, "goto"), StringComparison.OrdinalIgnoreCase))
            .Select(entry => new TemporaryAddress(Text(entry, "address")!, Text(entry, "description"),
                DateTimeOffset.TryParse(Text(entry, "created"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created) ? created : DateTimeOffset.UnixEpoch,
                Number(entry, "permanent") == 1 ? null : DateTimeOffset.FromUnixTimeSeconds(Number(entry, "validity") ?? 0)))];

    public Task AddTemporaryAddressAsync(string mailbox, TemporaryAddressTerm term, CancellationToken cancellationToken) => PostAsync("add/time_limited_alias", new JsonObject
    {
        ["username"] = mailbox, ["domain"] = mailbox[(mailbox.LastIndexOf('@') + 1)..], ["description"] = term.Description ?? "", ["validity"] = (term.Days ?? 1) * HoursPerDay, ["permanent"] = term.Days is null ? 1 : 0
    }, cancellationToken);

    public Task ChangeTemporaryAddressAsync(string address, TemporaryAddressTerm term, CancellationToken cancellationToken) => PostAsync("edit/time_limited_alias", new JsonObject
    {
        ["items"] = new JsonArray(address), ["attr"] = term.Days is { } days ? new JsonObject { ["validity"] = days * HoursPerDay } : new JsonObject { ["permanent"] = 1 }
    }, cancellationToken);

    public Task DeleteTemporaryAddressAsync(string address, CancellationToken cancellationToken) => PostAsync("delete/time_limited_alias", new JsonArray(address), cancellationToken);

    public async Task<IReadOnlyList<MailcowSource>> ListSourcesAsync(CancellationToken cancellationToken) =>
        [.. Items(await GetAsync("get/syncjob_source/all", cancellationToken)).OfType<JsonObject>()
            .Where(entry => Number(entry, "active") == 1 && Number(entry, "id") is not null && Text(entry, "name") is not null)
            .Select(entry => new MailcowSource((int)Number(entry, "id")!.Value, Text(entry, "name")!, Text(entry, "description"), Text(entry, "scope") ?? "user",
                [.. Words(entry["domains"])], [.. Words(entry["users"])], TakesPassword: Text(entry, "auth_type") != "XOAUTH2"))];

    public async Task<IReadOnlyList<MailcowSyncJob>> ListSyncJobsAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. Items(await GetAsync($"get/syncjobs/{Uri.EscapeDataString(mailbox)}/no_log", cancellationToken)).OfType<JsonObject>()
            .Where(entry => Number(entry, "id") is not null && Text(entry, "user2") is not null)
            .Select(entry => new MailcowSyncJob((int)Number(entry, "id")!.Value, Text(entry, "user2")!, (int)(Number(entry, "source_id") ?? 0), Text(entry, "source_name") ?? Text(entry, "source_host") ?? "",
                Text(entry, "user1") ?? "", Number(entry, "active") == 1, Number(entry, "is_running") == 1, HasRun: Text(entry, "last_run") is not null, HasSucceeded: Number(entry, "success") == 1,
                Text(entry, "exit_status"), (int)(Number(entry, "mins_interval") ?? 0), (int)(Number(entry, "maxage") ?? 0), Text(entry, "subfolder2") ?? ""))];

    public Task AddSyncJobAsync(string mailbox, MailFetchRequest request, CancellationToken cancellationToken) => PostAsync("add/syncjob", new JsonObject
    {
        ["username"] = mailbox, ["source_id"] = request.SourceId, ["user1"] = request.UserName, ["password1"] = request.Password, ["mins_interval"] = request.IntervalMinutes,
        ["maxage"] = request.MaxAgeDays ?? 0, ["subfolder2"] = request.Folder ?? "", ["exclude"] = "(?i)spam|(?i)junk", ["automap"] = 1, ["delete2duplicates"] = 1, ["subscribeall"] = 1,
        ["skipcrossduplicates"] = 0, ["delete1"] = 0, ["delete2"] = 0, ["active"] = 1
    }, cancellationToken);

    public Task ChangeSyncJobAsync(int id, MailFetchPatch patch, CancellationToken cancellationToken)
    {
        var attributes = new JsonObject();
        if (patch.IsActive is { } isActive)
        {
            attributes["active"] = isActive ? 1 : 0;
        }

        if (patch.Password is { } password)
        {
            // It is tried at once, and not when the time for the next look has come.
            (attributes["password1"], attributes["last_run"], attributes["success"]) = (password, "", "");
        }

        return PostAsync("edit/syncjob", new JsonObject { ["items"] = new JsonArray(id.ToString(CultureInfo.InvariantCulture)), ["attr"] = attributes }, cancellationToken);
    }

    public Task DeleteSyncJobAsync(int id, CancellationToken cancellationToken) => PostAsync("delete/syncjob", new JsonArray(id.ToString(CultureInfo.InvariantCulture)), cancellationToken);

    private static IEnumerable<string> Words(JsonNode? node) => Items(node).Select(item => item?.ToString()).OfType<string>();

    public async Task<IReadOnlyList<MailcowResource>> ListResourcesAsync(CancellationToken cancellationToken) =>
        [.. Items(await GetAsync("get/resource/all", cancellationToken)).OfType<JsonObject>()
            .Where(entry => (Number(entry, "active_int") ?? Number(entry, "active")) == 1 && Text(entry, "name") is not null && Text(entry, "domain") is not null)
            .Select(entry => new MailcowResource(Text(entry, "name")!, Text(entry, "domain")!, Text(entry, "description") ?? Text(entry, "name")!, Text(entry, "kind") ?? "thing"))];

    public async Task<(double Junk, double Refuse)> GetSpamScoreAsync(string? mailbox, CancellationToken cancellationToken)
    {
        // For a name that is no address mailcow answers with what counts for everybody.
        var answer = await GetAsync($"get/spam-score/{Uri.EscapeDataString(mailbox ?? "usual")}", cancellationToken) as JsonObject;
        return answer is not null && Text(answer, "score")?.Split(',') is [var junk, var refuse]
            && double.TryParse(junk, NumberStyles.Float, CultureInfo.InvariantCulture, out var first) && double.TryParse(refuse, NumberStyles.Float, CultureInfo.InvariantCulture, out var second)
                ? (first, second) : throw Unexpected("get/spam-score");
    }

    public Task SetSpamScoreAsync(string mailbox, (double Junk, double Refuse)? score, CancellationToken cancellationToken) => EditAsync("spam-score", mailbox, new()
    {
        ["spam_score"] = score is { } wanted ? string.Create(CultureInfo.InvariantCulture, $"{wanted.Junk},{wanted.Refuse}") : "default"
    }, cancellationToken);

    public async Task<IReadOnlyList<MailcowListedSender>> ListSendersAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. await ListSendersAsync("policy_wl_mailbox", mailbox, isTrusted: true, cancellationToken), .. await ListSendersAsync("policy_bl_mailbox", mailbox, isTrusted: false, cancellationToken)];

    private async Task<IEnumerable<MailcowListedSender>> ListSendersAsync(string route, string mailbox, bool isTrusted, CancellationToken cancellationToken) =>
        Items(await GetAsync($"get/{route}/{Uri.EscapeDataString(mailbox)}", cancellationToken)).OfType<JsonObject>()
            .Where(entry => Number(entry, "prefid") is not null && Text(entry, "object") is not null && Text(entry, "value") is not null)
            .Select(entry => new MailcowListedSender((int)Number(entry, "prefid")!.Value, Text(entry, "object")!, Text(entry, "value")!, isTrusted));

    public Task AddSenderAsync(string mailbox, string pattern, bool isTrusted, CancellationToken cancellationToken) => PostAsync("add/mailbox-policy", new JsonObject
    {
        ["username"] = mailbox, ["object_list"] = isTrusted ? "wl" : "bl", ["object_from"] = pattern
    }, cancellationToken);

    public Task DeleteSenderAsync(int id, CancellationToken cancellationToken) =>
        PostAsync("delete/mailbox-policy", new JsonArray(id.ToString(CultureInfo.InvariantCulture)), cancellationToken);

    public async Task<MailcowTransport?> FindTransportAsync(string mailbox, CancellationToken cancellationToken) =>
        await GetAsync($"get/mailbox/{Uri.EscapeDataString(mailbox)}", cancellationToken) is JsonObject found && found["attributes"] is JsonObject attributes
            ? new(Text(attributes, "quarantine_notification") ?? "never", Text(attributes, "quarantine_category") ?? "reject", Number(attributes, "tls_enforce_in") == 1, Number(attributes, "tls_enforce_out") == 1) : null;

    public Task SetQuarantineMailAsync(string mailbox, string often, CancellationToken cancellationToken) =>
        EditAsync("quarantine_notification", mailbox, new() { ["quarantine_notification"] = often }, cancellationToken);

    public Task SetQuarantineKindsAsync(string mailbox, string kinds, CancellationToken cancellationToken) =>
        EditAsync("quarantine_category", mailbox, new() { ["quarantine_category"] = kinds }, cancellationToken);

    public Task SetEncryptedWaysAsync(string mailbox, bool? arrival, bool? sending, CancellationToken cancellationToken)
    {
        var attributes = new JsonObject();
        if (arrival is { } isInWanted)
        {
            attributes["tls_enforce_in"] = isInWanted ? 1 : 0;
        }

        if (sending is { } isOutWanted)
        {
            attributes["tls_enforce_out"] = isOutWanted ? 1 : 0;
        }

        return EditAsync("tls_policy", mailbox, attributes, cancellationToken);
    }

    public async Task<IReadOnlyList<MailcowAlias>> ListAliasesAsync(string domain, CancellationToken cancellationToken) =>
        [.. Items(await GetAsync($"get/alias/all/{Uri.EscapeDataString(domain)}", cancellationToken)).OfType<JsonObject>()
            .Where(alias => Number(alias, "active_int") == 1 || Number(alias, "active") == 1)
            .Select(alias => new MailcowAlias(
                (Text(alias, "address") ?? "").ToLowerInvariant(),
                (Text(alias, "goto") ?? "").ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                Number(alias, "sender_allowed") == 1))];

    public async Task<IReadOnlyDictionary<string, string>> ListAliasDomainsAsync(CancellationToken cancellationToken) =>
        Items(await GetAsync("get/alias-domain/all", cancellationToken)).OfType<JsonObject>()
            .Where(entry => Number(entry, "active_int") == 1 || Number(entry, "active") == 1)
            .Where(entry => Text(entry, "alias_domain") is not null && Text(entry, "target_domain") is not null)
            .ToDictionary(entry => Text(entry, "alias_domain")!, entry => Text(entry, "target_domain")!, StringComparer.OrdinalIgnoreCase);

    private Task EditAsync(string what, string mailbox, JsonObject attributes, CancellationToken cancellationToken) =>
        PostAsync($"edit/{what}", new JsonObject { ["items"] = new JsonArray(mailbox), ["attr"] = attributes }, cancellationToken);

    private Task<JsonNode?> GetAsync(string route, CancellationToken cancellationToken) =>
        SendAsync(new(HttpMethod.Get, $"api/v1/{route}"), cancellationToken);

    private async Task PostAsync(string route, JsonNode body, CancellationToken cancellationToken)
    {
        var answer = await SendAsync(new(HttpMethod.Post, $"api/v1/{route}") { Content = JsonContent.Create(body) }, cancellationToken);
        var types = Items(answer).OfType<JsonObject>().Select(entry => Text(entry, "type")).ToArray();
        if (types.Length == 0 || types.Any(type => type != "success"))
        {
            // The answer repeats the request, so only its type may be written anywhere.
            throw new MailcowUnavailableException($"{route} was answered with {string.Join(", ", types)}.");
        }
    }

    private async Task<JsonNode?> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            var key = _key.Read();
            if (_refusedVersion == _key.Version)
            {
                throw new MailcowRefusedException("mailcow refused the API key. Nothing is sent until its file changes.");
            }

            request.Headers.Add("X-API-Key", key);
            try
            {
                using var response = await http.SendAsync(request, cancellationToken);
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    _refusedVersion = _key.Version;

                    // mailcow names the address it saw, which is what the operator has to allow.
                    var text = await response.Content.ReadAsStringAsync(cancellationToken);
                    throw new MailcowRefusedException($"mailcow refused the API key: {text[..Math.Min(text.Length, 200)]}");
                }

                await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonNode.ParseAsync(body, cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException
                || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw new MailcowUnavailableException("mailcow's administration API did not answer.", exception);
            }
        }
    }

    /// <summary>An empty list arrives as an empty object.</summary>
    private static IEnumerable<JsonNode?> Items(JsonNode? node) => node switch
    {
        JsonArray array => array,
        JsonObject { Count: > 0 } entries when entries.All(entry => int.TryParse(entry.Key, out _)) => entries.Select(entry => entry.Value),
        _ => []
    };

    private static string? Text(JsonObject node, string name) =>
        node[name] is JsonValue value ? value.ToString() is { Length: > 0 } text ? text : null : null;

    private static long? Number(JsonObject node, string name) => node[name] is JsonValue value
        ? value.GetValueKind() switch
        {
            JsonValueKind.True => 1,
            JsonValueKind.False => 0,
            _ => long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null
        }
        : null;

    private static MailcowUnavailableException Unexpected(string route) => new($"{route} was answered without an expected member.");
}
