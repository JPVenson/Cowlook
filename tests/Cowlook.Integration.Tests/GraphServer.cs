using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace Cowlook.Integration.Tests;

/// <summary>
/// Stands in for Microsoft Graph, as the documentation describes them: it gives only the members that were asked for, in
/// pages, with times in UTC, keeps changed and cancelled occurrences beside their series, and refuses what the real one refuses.
/// </summary>
internal sealed partial class GraphServer(IdentityServer identity) : IAsyncDisposable
{
    private const string Times = "yyyy-MM-ddTHH:mm:ss";
    private const string Utc = "yyyy-MM-ddTHH:mm:ssZ";
    private static readonly string[] Writable = ["subject", "body", "start", "end", "isAllDay", "location", "categories", "showAs", "sensitivity", "isReminderOn", "reminderMinutesBeforeStart", "attendees", "recurrence", "transactionId"];
    private static readonly string[] Private = ["showAs", "sensitivity", "categories", "isReminderOn", "reminderMinutesBeforeStart"];
    private readonly ConcurrentDictionary<string, Mailbox> _mailboxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private WebServer _server = null!;
    private int _version;

    public Uri Address => new(_server.Address, "/v1.0/");

    /// <summary>Method and path of everything that changed something, by mailbox, with the members that were sent.</summary>
    public ConcurrentQueue<(string Address, string Change)> Changes { get; } = new();

    public async Task StartAsync() => _server = await WebServer.StartAsync(AnswerAsync);

    public ValueTask DisposeAsync() => _server?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>Somebody writes to the calendar with another program, or Exchange enters an invitation.</summary>
    public string Add(string address, JsonObject item)
    {
        lock (_gate)
        {
            var mailbox = MailboxOf(address);
            return Store(mailbox, mailbox.Calendars.First().Key, item);
        }
    }

    public JsonObject? Find(string address, string subject)
    {
        lock (_gate)
        {
            return MailboxOf(address).Events.Values.FirstOrDefault(item => (string?)item["subject"] == subject);
        }
    }

    public void Remove(string address, string subject)
    {
        lock (_gate)
        {
            var events = MailboxOf(address).Events;
            events.Remove(events.First(item => (string?)item.Value["subject"] == subject).Key);
        }
    }

    private Mailbox MailboxOf(string address) => _mailboxes.GetOrAdd(address, _ =>
    {
        var mailbox = new Mailbox();
        mailbox.Lists["list"] = NewList("list", "Tasks", "defaultList");
        mailbox.Lists["flagged"] = NewList("flagged", "Flagged Emails", "flaggedEmails");
        mailbox.Calendars["main"] = new() { ["id"] = "main", ["name"] = "Calendar", ["hexColor"] = "", ["canEdit"] = true, ["isDefaultCalendar"] = true, ["isRemovable"] = false, ["owner"] = new JsonObject { ["address"] = address, ["name"] = "Olive" } };
        return mailbox;
    });

    private async Task AnswerAsync(HttpContext http)
    {
        var token = http.Request.Headers.Authorization.ToString().Replace("Bearer ", "", StringComparison.Ordinal);
        if (identity.FindOwner(token, "graph.microsoft.com") is not { } address)
        {
            await RefuseAsync(http, 401, "InvalidAuthenticationToken");
            return;
        }

        var body = http.Request.ContentLength > 0 && http.Request.HasJsonContentType() ? (JsonObject)(await JsonNode.ParseAsync(http.Request.Body))! : null;
        var (status, answer) = Answer(address, http.Request, http.Request.Path.Value!["/v1.0/me/".Length..].Split('/'), body);
        if (http.Request.Method != "GET" && status < 300)
        {
            Changes.Enqueue((address, $"{http.Request.Method} {string.Join('/', DescribePath(http.Request.Path.Value!.Split('/')[3..]))} {string.Join(',', body?.Select(member => member.Key) ?? [])}".TrimEnd()));
        }

        if (answer is string code)
        {
            await RefuseAsync(http, status, code);
            return;
        }

        http.Response.StatusCode = status;
        if (answer is JsonObject json)
        {
            await http.Response.WriteAsJsonAsync(json);
        }
    }

    /// <summary>Without the ids, which nobody can know.</summary>
    private static IEnumerable<string> DescribePath(string[] path) => Words.Contains(path[0]) ? path.Where(Words.Contains) : path.Where((_, index) => index != 1);

    private static Task RefuseAsync(HttpContext http, int status, string code)
    {
        http.Response.StatusCode = status;
        return http.Response.WriteAsJsonAsync(new { error = new { code, message = "No." } });
    }

    private (int Status, object? Answer) Answer(string address, HttpRequest request, string[] path, JsonObject? body)
    {
        lock (_gate)
        {
            var mailbox = MailboxOf(address);
            switch (request.Method, path)
            {
                case ("GET", ["calendars"]):
                    return (200, new JsonObject { ["value"] = new JsonArray([.. mailbox.Calendars.Values.Select(calendar => Select(calendar, request))]) });
                case ("POST", ["calendars"]):
                    var id = $"calendar-{++_version}";
                    mailbox.Calendars[id] = new() { ["id"] = id, ["name"] = body!["name"]!.DeepClone(), ["hexColor"] = "#0078D4", ["canEdit"] = true, ["isDefaultCalendar"] = false, ["isRemovable"] = true, ["owner"] = new JsonObject { ["address"] = address } };
                    return (201, mailbox.Calendars[id].DeepClone());
                case (_, ["calendars", var calendar, ..]) when !mailbox.Calendars.ContainsKey(calendar):
                    return (404, "ErrorItemNotFound");
                case ("PATCH", ["calendars", var calendar]):
                    mailbox.Calendars[calendar]["name"] = body!["name"]!.DeepClone();
                    return (200, mailbox.Calendars[calendar].DeepClone());
                case ("DELETE", ["calendars", var calendar]):
                    mailbox.Calendars.Remove(calendar);
                    return (204, null);
                case ("GET", ["calendars", var calendar, "events"]):
                    return (200, Page(request, [.. mailbox.Events.Values.Where(item => (string?)item["calendar"] == calendar && Matches(item, request))]));
                case ("GET", ["calendars", var calendar, "events", var key]):
                    return mailbox.Events.TryGetValue(key, out var found) && (string?)found["calendar"] == calendar ? (200, Show(found, request)) : (404, "ErrorItemNotFound");
                case ("POST", ["calendars", var calendar, "events"]):
                    return Create(mailbox, calendar, body!, request);
                case ("GET", ["events", var key, "instances"]):
                    return mailbox.Events.TryGetValue(key, out var series) ? (200, Page(request, Expand(series, request))) : (404, "ErrorItemNotFound");
                case ("POST", ["events", var key, "accept" or "tentativelyAccept" or "decline"]):
                    return Respond(mailbox, key, path[2]);
                case (_, ["events", var key]) when mailbox.Events.TryGetValue(key, out var item):
                    return request.Method switch
                    {
                        "GET" => (200, Show(item, request)),
                        "PATCH" => Change(item, body!) is { } refusal ? refusal : (200, Show(item, request)),
                        _ => (mailbox.Events.Remove(key) ? 204 : 404, null)
                    };
                case ("PATCH" or "DELETE", ["events", var key]) when key.Split('.') is [var master, var day] && mailbox.Events.TryGetValue(master, out var item):
                    return ChangeOccurrence(item, day, request.Method == "DELETE" ? null : body, request);
                default:
                    return AnswerEntries(mailbox, request, path, body);
            }
        }
    }

    private (int, object?) Create(Mailbox mailbox, string calendar, JsonObject body, HttpRequest request)
    {
        if (Check(body, isMine: true) is { } refusal)
        {
            return refusal;
        }

        if (mailbox.Events.Values.Any(item => (string?)item["transactionId"] == (string?)body["transactionId"] && body["transactionId"] is not null))
        {
            return (409, "ErrorDuplicateTransactionId");
        }

        return (201, Show(mailbox.Events[Store(mailbox, calendar, body)], request));
    }

    private string Store(Mailbox mailbox, string calendar, JsonObject body)
    {
        var id = $"event-{++_version}_=";
        var item = (JsonObject)body.DeepClone();
        (item["id"], item["calendar"], item["type"]) = (id, calendar, body["recurrence"] is null ? "singleInstance" : "seriesMaster");
        item["iCalUId"] ??= $"040000008200E0{_version:X8}";
        item["isOrganizer"] ??= true;
        item["organizer"] ??= new JsonObject { ["emailAddress"] = new JsonObject { ["address"] = "organizer@example.test", ["name"] = "Olive" } };
        item["createdDateTime"] = "2026-12-01T08:00:00Z";
        (item["exceptions"], item["cancelled"]) = (new JsonObject(), new JsonArray());
        Touch(item);
        mailbox.Events[id] = item;
        return id;
    }

    private void Touch(JsonObject item) => (item["changeKey"], item["lastModifiedDateTime"]) = ($"version-{++_version}", "2026-12-02T08:00:00Z");

    private (int, object?)? Change(JsonObject item, JsonObject body)
    {
        if (Check(body, (bool)item["isOrganizer"]!, item) is { } refusal)
        {
            return refusal;
        }

        foreach (var (name, value) in body)
        {
            item[name] = value?.DeepClone();
        }

        item["type"] = item["recurrence"] is null ? "singleInstance" : "seriesMaster";
        Touch(item);
        return null;
    }

    private static (int, object?)? Check(JsonObject body, bool isMine, JsonObject? stored = null)
    {
        if (body.FirstOrDefault(member => !Writable.Contains(member.Key)) is { Key: { } unknown })
        {
            return (400, $"UnknownMember{unknown}");
        }

        if (!isMine && body.Any(member => !Private.Contains(member.Key)))
        {
            return (403, "ErrorAccessDenied");
        }

        var (start, recurrence) = (body["start"] ?? stored?["start"], body["recurrence"]);
        return recurrence is not null && (string?)recurrence["range"]!["startDate"] != ((string)start!["dateTime"]!)[..10] ? (400, "ErrorOccurrenceStartDate") : null;
    }

    private (int, object?) ChangeOccurrence(JsonObject series, string day, JsonObject? body, HttpRequest request)
    {
        var original = DateTime.ParseExact(day, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
        Touch(series);
        if (body is null)
        {
            ((JsonArray)series["cancelled"]!).Add($"OID.{series["id"]}.{ToLocal(original, ZoneOf(series)):yyyy-MM-dd}");
            ((JsonObject)series["exceptions"]!).Remove(day);
            return (204, null);
        }

        if (Check(body, (bool)series["isOrganizer"]!) is { } refusal)
        {
            return refusal;
        }

        var exception = (JsonObject?)series["exceptions"]![day] ?? OccurrenceAt(series, original);
        ((JsonObject)series["exceptions"]!).Remove(day);
        foreach (var (name, value) in body)
        {
            exception[name] = value?.DeepClone();
        }

        exception["type"] = "exception";
        series["exceptions"]![day] = exception;
        return (200, Show(exception, request));
    }

    private static (int, object?) Respond(Mailbox mailbox, string key, string action)
    {
        if (!mailbox.Events.TryGetValue(key, out var item))
        {
            return (404, "ErrorItemNotFound");
        }

        if ((bool)item["isOrganizer"]!)
        {
            return (400, "ErrorInvalidRequest");
        }

        if (action == "decline")
        {
            mailbox.Events.Remove(key);
        }

        item["responseStatus"] = new JsonObject { ["response"] = action == "accept" ? "accepted" : "tentativelyAccepted" };
        item["changeKey"] = $"{item["changeKey"]}+";
        return (202, null);
    }

    private static JsonObject OccurrenceAt(JsonObject series, DateTime original)
    {
        var length = ToUtc(series["end"]!) - ToUtc(series["start"]!);
        var item = (JsonObject)series.DeepClone();
        foreach (var name in new[] { "exceptions", "cancelled", "recurrence", "transactionId" })
        {
            item.Remove(name);
        }

        (item["id"], item["type"], item["seriesMasterId"]) = ($"{series["id"]}.{original:yyyyMMdd'T'HHmmss}", "occurrence", (string?)series["id"]);
        item["originalStart"] = original.ToString(Utc, CultureInfo.InvariantCulture);
        var zone = ZoneOf(series);
        item["start"] = new JsonObject { ["dateTime"] = ToLocal(original, zone).ToString(Times, CultureInfo.InvariantCulture), ["timeZone"] = zone };
        item["end"] = new JsonObject { ["dateTime"] = ToLocal(original + length, zone).ToString(Times, CultureInfo.InvariantCulture), ["timeZone"] = zone };
        return item;
    }

    /// <summary>Daily and weekly series are enough for the tests.</summary>
    private static JsonObject[] Expand(JsonObject series, HttpRequest request)
    {
        var (from, to) = (DateTime.Parse(request.Query["startDateTime"]!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), DateTime.Parse(request.Query["endDateTime"]!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal));
        var (pattern, zone, first) = (series["recurrence"]!["pattern"]!, ZoneOf(series), DateTime.Parse((string)series["start"]!["dateTime"]!, CultureInfo.InvariantCulture));
        var step = (int)pattern["interval"]! * ((string?)pattern["type"] == "weekly" ? 7 : 1);
        return [.. Enumerable.Range(0, 400).Select(index => TimeZoneInfo.ConvertTimeToUtc(first.AddDays(index * step), TimeZoneInfo.FindSystemTimeZoneById(zone)))
            .Select(original => (JsonObject?)series["exceptions"]![original.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture)]?.DeepClone() ?? OccurrenceAt(series, original))
            .Where(item => ToUtc(item["start"]!) < to && ToUtc(item["end"]!) > from)];
    }

    private static JsonObject Page(HttpRequest request, JsonObject[] items, Func<JsonObject, HttpRequest, JsonObject>? show = null)
    {
        const int size = 2;
        var skip = int.TryParse(request.Query["$skiptoken"], out var given) ? given : 0;
        var page = new JsonObject { ["value"] = new JsonArray([.. items.Skip(skip).Take(size).Select(item => (show ?? Show)(item, request))]) };
        if (items.Length > skip + size)
        {
            page["@odata.nextLink"] = $"{request.Scheme}://{request.Host}{request.Path}?{string.Join('&', request.Query.Where(pair => pair.Key != "$skiptoken").Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value!)}"))}&$skiptoken={skip + size}";
        }

        return page;
    }

    private static bool Matches(JsonObject item, HttpRequest request) =>
        request.Query["$filter"].ToString() is not { Length: > 0 } filter || filter == $"iCalUId eq '{(string?)item["iCalUId"]}'";

    /// <summary>As the service answers: in UTC, and with nothing nobody has asked for.</summary>
    private static JsonObject Show(JsonObject stored, HttpRequest request)
    {
        var item = (JsonObject)stored.DeepClone();
        if (stored["start"] is { } start)
        {
            var isAllDay = (bool?)stored["isAllDay"] == true;
            (item["originalStartTimeZone"], item["originalEndTimeZone"]) = ((string?)start["timeZone"], (string?)start["timeZone"]);
            foreach (var name in new[] { "start", "end" })
            {
                var time = isAllDay ? DateTime.Parse((string)stored[name]!["dateTime"]!, CultureInfo.InvariantCulture) : ToUtc(stored[name]!);
                item[name] = new JsonObject { ["dateTime"] = time.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture), ["timeZone"] = "UTC" };
            }
        }

        if (request.Query["$expand"] == "exceptionOccurrences")
        {
            item["exceptionOccurrences"] = new JsonArray([.. ((JsonObject)stored["exceptions"]!).Select(exception => Show((JsonObject)exception.Value!, new DefaultHttpContext().Request))]);
            item["cancelledOccurrences"] = stored["cancelled"]!.DeepClone();
        }

        return Select(item, request);
    }

    private static JsonObject Select(JsonObject item, HttpRequest request)
    {
        var copy = (JsonObject)item.DeepClone();
        if (request.Query["$select"].ToString() is { Length: > 0 } wanted)
        {
            foreach (var name in copy.Select(member => member.Key).Except(wanted.Split(',')).ToArray())
            {
                copy.Remove(name);
            }
        }

        return copy;
    }

    private static string ZoneOf(JsonObject item) => (string?)item["start"]!["timeZone"] ?? "UTC";

    private static DateTime ToUtc(JsonNode time) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.Parse((string)time["dateTime"]!, CultureInfo.InvariantCulture), TimeZoneInfo.FindSystemTimeZoneById((string?)time["timeZone"] ?? "UTC"));

    private static DateTime ToLocal(DateTime utc, string zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(zone));

    private sealed class Mailbox
    {
        public Dictionary<string, JsonObject> Calendars { get; } = [];
        public Dictionary<string, JsonObject> Events { get; } = [];
        public Dictionary<string, JsonObject> Folders { get; } = [];
        public Dictionary<string, JsonObject> Contacts { get; } = [];
        public Dictionary<string, JsonObject> Lists { get; } = [];
        public Dictionary<string, JsonObject> Tasks { get; } = [];
    }
}
