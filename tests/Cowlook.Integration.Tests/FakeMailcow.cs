using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Cowlook.Core.Configuration;
using Cowlook.Providers.Mailcow;
using Cowlook.Providers.Mailcow.Api;
using Cowlook.Providers.Mailcow.Broker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cowlook.Integration.Tests;

/// <summary>
/// A stand-in for mailcow's web server with a real broker in front of it. Its answers have the form that the test server of
/// WP-004 gave, numbers as text included.
/// </summary>
internal sealed class FakeMailcow : IAsyncDisposable
{
    public const string BrokerToken = "tttttttttttttttttttttttttttttttt";
    private const string ApiKey = "the-api-key";
    private const string ClientSecret = "the-client-secret";

    private readonly string _directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"broker-{Guid.NewGuid():N}")).FullName;
    private readonly ConcurrentDictionary<string, string> _codes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);
    private readonly WebApplication _mailcow;
    private readonly WebApplication _broker;
    private int _nextId;

    private FakeMailcow(TimeProvider clock, bool showsQuarantine, bool offersTemporaryAddresses, bool offersSpamFilter)
    {
        File.WriteAllText(Path.Combine(_directory, "secret"), ClientSecret);
        File.WriteAllText(Path.Combine(_directory, "key"), ApiKey);
        var mailcow = WebApplication.CreateSlimBuilder();
        mailcow.WebHost.UseTestServer();
        _mailcow = mailcow.Build();
        MapOAuth();
        MapApi();

        var backEnd = new BackEndOptions("mailcow", "mailcow", "mailcow", "mailcow.example", new("https://mailcow.example/"), null, null,
            new("client", new("secret", Path.Combine(_directory, "secret")), new("key", Path.Combine(_directory, "key")), "mail.example") { ShowsQuarantine = showsQuarantine, OffersTemporaryAddresses = offersTemporaryAddresses, OffersSpamFilter = offersSpamFilter },
            new(new("mailcow.example", 993), 400), new("mailcow.example", 465), new(true, false, false), new(new("mailcow.example", 4190)));
        var hosting = new HostingOptions(new("https://mail.example/"), [], 1);
        var broker = WebApplication.CreateSlimBuilder();
        broker.WebHost.UseTestServer();
        broker.Services.AddSingleton(clock);
        broker.Services.AddBroker(backEnd, hosting, _directory);
        broker.Services.Replace(ServiceDescriptor.Singleton<IMailcowApi>(_ => new MailcowApi(_mailcow.GetTestClient(), backEnd)));
        broker.Services.Replace(ServiceDescriptor.Singleton(_ => new MailcowOAuthClient(_mailcow.GetTestClient(), backEnd, hosting)));
        _broker = broker.Build();
        _broker.MapBroker(BrokerToken);
    }

    /// <summary>mailbox address → its JSON as the API returns it.</summary>
    public Dictionary<string, JsonObject> Mailboxes { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<JsonObject>> AppPasswords { get; } = new(StringComparer.Ordinal);

    /// <summary>Everybody's held back mail, as mailcow keeps it in one list.</summary>
    public ConcurrentDictionary<int, JsonObject> Quarantine { get; } = [];
    public ConcurrentQueue<int> Released { get; } = [];

    /// <summary>Everybody's temporary addresses.</summary>
    public ConcurrentDictionary<string, (string Mailbox, string Description, int Hours, bool IsPermanent)> TemporaryAddresses { get; } = new(StringComparer.Ordinal);
    /// <summary>As they were sent.</summary>
    public ConcurrentDictionary<int, JsonObject> SyncJobs { get; } = new();

    /// <summary>Of those who have chosen some.</summary>
    public ConcurrentDictionary<string, string> SpamScores { get; } = new(StringComparer.Ordinal);

    /// <summary>The senders everybody has listed, of mailboxes and of domains.</summary>
    public ConcurrentDictionary<int, (string Owner, string List, string Pattern)> Policies { get; } = new();
    public int QuarantineRequests { get; private set; }
    public bool RefusesRelease { get; set; }

    /// <summary>What every call to mailcow is answered with instead, or null.</summary>
    public int? Failure { get; set; }

    public GrantKeeper Keeper => _broker.Services.GetRequiredService<GrantKeeper>();

    public static async Task<FakeMailcow> StartAsync(TimeProvider clock, bool showsQuarantine = false, bool offersTemporaryAddresses = false, bool offersSpamFilter = false)
    {
        var fake = new FakeMailcow(clock, showsQuarantine, offersTemporaryAddresses, offersSpamFilter);
        await fake._mailcow.StartAsync();
        await fake._broker.StartAsync();
        return fake;
    }

    private static IResult Done(bool isDone) => Results.Json(new[] { new { type = isDone ? "success" : "danger", msg = "mailbox_modified" } });

    public BrokerClient CreateBrokerClient(string token = BrokerToken) =>
        new(new("http://broker/"), token, _broker.GetTestServer().CreateHandler());

    public HttpClient OpenBroker() => _broker.GetTestClient();

    public void AddMailbox(string address, string created = "2025-01-01 10:00:00") => Mailboxes[address] = new()
    {
        ["username"] = address, ["domain"] = address[(address.IndexOf('@') + 1)..], ["name"] = "Alice Example", ["active_int"] = "1",
        ["created"] = created, ["authsource"] = "mailcow", ["sender_acl"] = new JsonArray(),
        ["attributes"] = new JsonObject { ["force_pw_update"] = "0", ["passwd_update"] = "2025-01-01 10:00:00" }
    };

    public void HoldBack(int id, string mailbox, string subject, long created, string action = "reject", bool hasVirus = false) => Quarantine[id] = new()
    {
        ["id"] = id, ["qid"] = $"Q{id}", ["subject"] = subject, ["virus_flag"] = hasVirus ? 1 : 0, ["score"] = "17.50", ["rcpt"] = mailbox, ["sender"] = "sender@elsewhere.example",
        ["action"] = action, ["created"] = created, ["notified"] = 0
    };

    /// <summary>What the person does at mailcow after cowlook has sent them there.</summary>
    /// <returns>The address mailcow sends the browser back to.</returns>
    public Uri Confirm(Uri authorization, string mailbox)
    {
        var query = System.Web.HttpUtility.ParseQueryString(authorization.Query);
        if (authorization.GetLeftPart(UriPartial.Path) != "https://mailcow.example/oauth/authorize" || query["client_id"] != "client"
            || query["response_type"] != "code" || query["redirect_uri"] != "https://mail.example/auth/oauth/mailcow/callback")
        {
            throw new InvalidOperationException($"mailcow would refuse {authorization}");
        }

        var code = Guid.NewGuid().ToString("N");
        _codes[code] = mailbox;
        return new($"{query["redirect_uri"]}?code={code}&state={query["state"]}");
    }

    public async ValueTask DisposeAsync()
    {
        await _broker.DisposeAsync();
        await _mailcow.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    private void MapOAuth()
    {
        _mailcow.MapPost("/oauth/token", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            if (Failure is { } failure)
            {
                return Results.StatusCode(failure);
            }

            if (form["client_id"] != "client" || form["client_secret"] != ClientSecret)
            {
                return Results.Json(new { error = "invalid_client" }, statusCode: 400);
            }

            if (!_codes.TryRemove(form["code"].ToString(), out var mailbox) || form["redirect_uri"] != "https://mail.example/auth/oauth/mailcow/callback")
            {
                return Results.Json(new { error = "invalid_grant" }, statusCode: 400);
            }

            var token = Guid.NewGuid().ToString("N");
            _tokens[token] = mailbox;
            return Results.Json(new { access_token = token, expires_in = 86400, token_type = "Bearer", scope = "profile" });
        });
        _mailcow.MapGet("/oauth/profile", (HttpRequest request) =>
            _tokens.TryGetValue(request.Headers.Authorization.ToString().Replace("Bearer ", ""), out var mailbox) && mailbox.Length != 0
                ? Results.Json(new { success = true, email = mailbox, full_name = "Alice Example", active = 1 })
                : Results.Json(new { success = false }));
    }

    private void MapApi()
    {
        var api = _mailcow.MapGroup("/api/v1").AddEndpointFilter(async (context, next) =>
            Failure is { } failure ? Results.StatusCode(failure)
            : context.HttpContext.Request.Headers["X-API-Key"] == ApiKey ? await next(context)
            : Results.Json(new { type = "error", msg = "api access not allowed for ip 172.22.1.1" }, statusCode: 401));
        api.MapGet("/get/mailbox/{address}", (string address) => Results.Json(Mailboxes.GetValueOrDefault(address) ?? []));
        api.MapGet("/get/domain/{domain}", (string domain) => Results.Json(new { domain_name = domain, active_int = 1 }));
        api.MapGet("/get/passwordpolicy", () => Results.Json(new { length = "6", chars = "0" }));
        api.MapGet("/get/app-passwd/all/{address}", (string address) =>
            AppPasswords.GetValueOrDefault(address) is { Count: > 0 } entries ? Results.Json(entries) : Results.Json(new JsonObject()));
        api.MapGet("/get/alias/all/{domain}", () => Results.Json(new JsonObject()));
        api.MapGet("/get/alias-domain/all", () => Results.Json(new JsonObject()));
        api.MapPost("/add/app-passwd", (JsonObject body) =>
        {
            var address = (string)body["username"]!;
            AppPasswords.TryAdd(address, []);
            AppPasswords[address].Add(new() { ["id"] = ++_nextId, ["name"] = (string)body["app_name"]!, ["active"] = (int)body["active"]!,
                ["password"] = (string)body["app_passwd"]! });
            return Results.Json(new[] { new { type = "success", msg = "app_passwd_added" } });
        });
        api.MapGet("/get/quarantine/all", () =>
        {
            QuarantineRequests++;
            return Quarantine.IsEmpty ? Results.Json(new JsonObject()) : Results.Json(Quarantine.Values.Select(item => item.DeepClone()));
        });
        api.MapGet("/get/quarantine/{id:int}", (int id) =>
        {
            var item = (JsonObject)Quarantine[id].DeepClone();
            item["msg"] = $"Subject: {item["subject"]}\r\n\r\nText\r\n";
            return Results.Json(item);
        });
        api.MapPost("/edit/qitem", (JsonObject body) =>
        {
            var id = int.Parse((string)body["items"]![0]!, System.Globalization.CultureInfo.InvariantCulture);
            if (RefusesRelease || (string)body["attr"]!["action"]! != "release")
            {
                return Results.Json(new[] { new { type = "danger", msg = new[] { "release_send_failed", $"{id}" } } });
            }

            Quarantine.TryRemove(id, out _);
            Released.Enqueue(id);
            return Results.Json(new[] { new { type = "danger", msg = new[] { "ham_learn_error", $"{id} already learned" } }, new { type = "success", msg = new[] { "item_released", $"{id}" } } });
        });
        api.MapGet("/get/time_limited_aliases/{mailbox}", (string mailbox) =>
        {
            var found = TemporaryAddresses.Where(entry => entry.Value.Mailbox == mailbox).Select(entry => new
            {
                address = entry.Key, @goto = entry.Value.Mailbox, description = entry.Value.Description, created = "2026-12-27 12:00:00", modified = (string?)null,
                validity = $"{1_800_000_000 + entry.Value.Hours}", permanent = entry.Value.IsPermanent ? "1" : "0"
            }).ToArray();
            return found.Length == 0 ? Results.Json(new JsonObject()) : Results.Json(found);
        });
        api.MapPost("/add/time_limited_alias", (JsonObject body) =>
        {
            TemporaryAddresses[$"made.{++_nextId}@{body["domain"]}"] = ((string)body["username"]!, (string)body["description"]!, (int)body["validity"]!, (int)body["permanent"]! == 1);
            return Results.Json(new[] { new { type = "success", msg = new[] { "mailbox_modified", (string)body["username"]! } } });
        });
        api.MapPost("/edit/time_limited_alias", (JsonObject body) =>
        {
            var address = (string)body["items"]![0]!;
            var isPermanent = body["attr"]!["permanent"] is not null;
            TemporaryAddresses[address] = TemporaryAddresses[address] with { IsPermanent = isPermanent, Hours = isPermanent ? 0 : (int)body["attr"]!["validity"]! };
            return Results.Json(new[] { new { type = "success", msg = "mailbox_modified" } });
        });
        api.MapPost("/delete/time_limited_alias", (string[] addresses) =>
        {
            TemporaryAddresses.TryRemove(addresses[0], out _);
            return Results.Json(new[] { new { type = "success", msg = "mailbox_modified" } });
        });
        api.MapGet("/get/resource/all", () => Results.Json(new[]
        {
            new { name = "room1@example.test", kind = "location", multiple_bookings = 1, description = "Room 1", active = 1, active_int = 1, domain = "example.test", local_part = "room1" },
            new { name = "room2@example.test", kind = "location", multiple_bookings = 1, description = "Closed", active = 0, active_int = 0, domain = "example.test", local_part = "room2" },
            new { name = "van@other.test", kind = "thing", multiple_bookings = 0, description = "Van", active = 1, active_int = 1, domain = "other.test", local_part = "van" }
        }));
        api.MapGet("/get/syncjob_source/all", () => Results.Json(new[] { new { id = 1, name = "Provider", description = "", scope = "all", host1 = "imap.old.example", auth_type = "PLAIN", active = 1, domains = Array.Empty<string>(), users = Array.Empty<string>() } }));
        api.MapGet("/get/syncjobs/{mailbox}/no_log", (string mailbox) =>
        {
            var found = SyncJobs.Where(entry => (string)entry.Value["username"]! == mailbox).Select(entry => new
            {
                id = entry.Key, user2 = mailbox, source_id = (int)entry.Value["source_id"]!, source_name = "Provider", user1 = (string)entry.Value["user1"]!, active = (int)entry.Value["active"]!, is_running = 0,
                last_run = (string?)null, success = (int?)null, exit_status = (string?)null, mins_interval = (int)entry.Value["mins_interval"]!, maxage = (int)entry.Value["maxage"]!, subfolder2 = (string)entry.Value["subfolder2"]!
            }).ToArray();
            return found.Length == 0 ? Results.Json(new JsonObject()) : Results.Json(found);
        });
        api.MapPost("/add/syncjob", (JsonObject body) => Done(SyncJobs.TryAdd(++_nextId, body)));
        api.MapPost("/edit/syncjob", (JsonObject body) =>
        {
            foreach (var (name, value) in body["attr"]!.AsObject())
            {
                SyncJobs[int.Parse((string)body["items"]![0]!, System.Globalization.CultureInfo.InvariantCulture)][name] = value!.DeepClone();
            }

            return Done(true);
        });
        api.MapPost("/delete/syncjob", (string[] ids) => Done(SyncJobs.TryRemove(int.Parse(ids[0], System.Globalization.CultureInfo.InvariantCulture), out _)));
        api.MapGet("/get/spam-score/{mailbox}", (string mailbox) => Results.Json(new { score = SpamScores.GetValueOrDefault(mailbox, "8,15") }));
        api.MapPost("/edit/spam-score", (JsonObject body) =>
        {
            var (mailbox, score) = ((string)body["items"]![0]!, (string)body["attr"]!["spam_score"]!);
            SpamScores.TryRemove(mailbox, out _);
            return Done(score == "default" || SpamScores.TryAdd(mailbox, score));
        });
        foreach (var list in new[] { "wl", "bl" })
        {
            api.MapGet($"/get/policy_{list}_mailbox/{{mailbox}}", (string mailbox) =>
            {
                var found = Policies.Where(entry => entry.Value.List == list && (entry.Value.Owner == mailbox || entry.Value.Owner == mailbox[(mailbox.IndexOf('@') + 1)..]))
                    .Select(entry => new { @object = entry.Value.Owner, value = entry.Value.Pattern, prefid = $"{entry.Key}" }).ToArray();
                return found.Length == 0 ? Results.Json(new JsonObject()) : Results.Json(found);
            });
        }

        api.MapPost("/add/mailbox-policy", (JsonObject body) => Done(Policies.TryAdd(++_nextId, ((string)body["username"]!, (string)body["object_list"]!, (string)body["object_from"]!))));
        api.MapPost("/delete/mailbox-policy", (string[] ids) => Done(Policies.TryRemove(int.Parse(ids[0], System.Globalization.CultureInfo.InvariantCulture), out _)));
        foreach (var what in new[] { "quarantine_notification", "quarantine_category", "tls_policy" })
        {
            api.MapPost($"/edit/{what}", (JsonObject body) =>
            {
                foreach (var (name, value) in body["attr"]!.AsObject())
                {
                    ((JsonObject)Mailboxes[(string)body["items"]![0]!]["attributes"]!)[name] = value!.ToString();
                }

                return Done(true);
            });
        }

        api.MapPost("/delete/qitem", (string[] ids) =>
        {
            foreach (var id in ids)
            {
                Quarantine.TryRemove(int.Parse(id, System.Globalization.CultureInfo.InvariantCulture), out _);
            }

            return Results.Json(new[] { new { type = "success", msg = new[] { "item_deleted", ids[0] } } });
        });
        api.MapPost("/delete/app-passwd", (string[] ids) =>
        {
            foreach (var entries in AppPasswords.Values)
            {
                entries.RemoveAll(entry => ids.Contains(entry["id"]!.ToString()));
            }

            return Results.Json(new[] { new { type = "success", msg = "app_passwd_removed" } });
        });
    }
}
