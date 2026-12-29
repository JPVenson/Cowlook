using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace Cowlook.Integration.Tests;

/// <summary>Contacts and the lists of Microsoft To Do, as the documentation describes them.</summary>
internal sealed partial class GraphServer
{
    private const string Mark = "singleValueExtendedProperties";
    private static readonly string[] Words = ["contacts", "contactFolders", "todo", "lists", "tasks", "checklistItems"];
    private static readonly string[] OfContact = ["displayName", "givenName", "surname", "middleName", "title", "generation", "nickName", "emailAddresses", "homePhones", "businessPhones", "mobilePhone", "homeAddress",
        "businessAddress", "otherAddress", "birthday", "companyName", "department", "jobTitle", "businessHomePage", "personalNotes", "categories", Mark];
    private static readonly string[] OfTask = ["title", "body", "startDateTime", "dueDateTime", "status", "importance", "categories", "isReminderOn", "reminderDateTime", "recurrence", Mark];

    /// <summary>Another program adds somebody to the main folder.</summary>
    public void AddContact(string address, JsonObject contact)
    {
        lock (_gate)
        {
            StoreEntry(MailboxOf(address).Contacts, "main", contact);
        }
    }

    public JsonObject? FindContact(string address, string name)
    {
        lock (_gate)
        {
            return MailboxOf(address).Contacts.Values.FirstOrDefault(item => (string?)item["displayName"] == name);
        }
    }

    /// <summary>Another program adds a task to the list that is always there.</summary>
    public void AddTask(string address, JsonObject task, params (string Title, bool IsDone)[] steps)
    {
        lock (_gate)
        {
            var item = StoreEntry(MailboxOf(address).Tasks, "list", Complete(task));
            item["checklistItems"] = new JsonArray([.. steps.Select(step => (JsonNode)new JsonObject { ["id"] = $"step-{++_version}", ["displayName"] = step.Title, ["isChecked"] = step.IsDone })]);
        }
    }

    public IReadOnlyList<JsonObject> FindTasks(string address, string title)
    {
        lock (_gate)
        {
            return [.. MailboxOf(address).Tasks.Values.Where(item => (string?)item["title"] == title)];
        }
    }

    private (int Status, object? Answer) AnswerEntries(Mailbox mailbox, HttpRequest request, string[] path, JsonObject? body)
    {
        switch (request.Method, path)
        {
            case ("PUT", ["contacts", var contact, "photo", "$value"]) when mailbox.Contacts.TryGetValue(contact, out var person):
                person["picture"] = request.ContentType;
                return (200, null);
            case (_, ["contacts", ..]):
                return AnswerEntry(mailbox.Contacts, "main", OfContact, request, path[1..], body);
            case ("GET", ["contactFolders"]):
                return (200, Page(request, [.. mailbox.Folders.Values], Select));
            case ("POST", ["contactFolders"]):
                return (201, (mailbox.Folders[$"folder-{++_version}"] = new() { ["id"] = $"folder-{_version}", ["displayName"] = body!["displayName"]!.DeepClone() }).DeepClone());
            case (_, ["contactFolders", var folder, ..]) when !mailbox.Folders.ContainsKey(folder):
                return (404, "ErrorItemNotFound");
            case (_, ["contactFolders", var folder, "contacts", ..]):
                return AnswerEntry(mailbox.Contacts, folder, OfContact, request, path[3..], body);
            case (_, ["contactFolders", var folder]):
                return ChangeCollection(mailbox.Folders, folder, request, body);
            case ("GET", ["todo", "lists"]):
                return (200, Page(request, [.. mailbox.Lists.Values], (item, _) => (JsonObject)item.DeepClone()));
            case ("POST", ["todo", "lists"]):
                return (201, (mailbox.Lists[$"list-{++_version}"] = NewList($"list-{_version}", (string)body!["displayName"]!, "none")).DeepClone());
            case (_, ["todo", "lists", var list, ..]) when !mailbox.Lists.ContainsKey(list):
                return (404, "ErrorItemNotFound");
            case (_, ["todo", "lists", var list]):
                return (string?)mailbox.Lists[list]["wellknownListName"] != "none" && request.Method != "GET" ? (400, "invalidRequest") : ChangeCollection(mailbox.Lists, list, request, body);
            case (_, ["todo", "lists", var list, "tasks", var task, "checklistItems", ..]):
                return mailbox.Tasks.TryGetValue(task, out var parent) && (string?)parent["in"] == list ? ChangeStep(parent, request, path[6..], body) : (404, "ErrorItemNotFound");
            case (_, ["todo", "lists", var list, "tasks", ..]):
                return AnswerEntry(mailbox.Tasks, list, OfTask, request, path[4..], body);
            default:
                return (404, "ErrorItemNotFound");
        }
    }

    private static (int, object?) ChangeCollection(Dictionary<string, JsonObject> all, string id, HttpRequest request, JsonObject? body)
    {
        if (request.Method == "DELETE")
        {
            all.Remove(id);
            return (204, null);
        }

        all[id]["displayName"] = body?["displayName"]?.DeepClone() ?? all[id]["displayName"]!.DeepClone();
        return (200, all[id].DeepClone());
    }

    private (int, object?) AnswerEntry(Dictionary<string, JsonObject> all, string place, string[] writable, HttpRequest request, string[] path, JsonObject? body)
    {
        if (body?.FirstOrDefault(member => !writable.Contains(member.Key)) is { Key: { } unknown })
        {
            return (400, $"UnknownMember{unknown}");
        }

        if (body is not null && CheckLimits(body) is { } refusal)
        {
            return refusal;
        }

        if (path.Length == 0)
        {
            return request.Method == "GET"
                ? (200, Page(request, [.. all.Values.Where(item => (string?)item["in"] == place && HasMark(item, request))], ShowEntry))
                : body!["recurrence"] is not null && body["dueDateTime"] is null ? (400, "invalidRequest")
                : (201, ShowEntry(StoreEntry(all, place, writable == OfTask ? Complete(body) : body), request));
        }

        if (!all.TryGetValue(path[0], out var item) || (string?)item["in"] != place)
        {
            return (404, "ErrorItemNotFound");
        }

        switch (request.Method)
        {
            case "GET":
                return (200, ShowEntry(item, request));
            case "DELETE":
                all.Remove(path[0]);
                return (204, null);
        }

        // Another name makes the service write the whole one anew, unless that comes along.
        if (writable == OfContact && !body!.ContainsKey("displayName") && (body.ContainsKey("givenName") || body.ContainsKey("surname")))
        {
            item["displayName"] = $"{body["givenName"] ?? item["givenName"]} {body["surname"] ?? item["surname"]}";
        }

        foreach (var (name, value) in body!)
        {
            item[name] = value?.DeepClone();
        }

        if ((string?)body["status"] == "completed")
        {
            CompleteTask(all, item);
        }

        TouchEntry(item);
        return (200, ShowEntry(item, request));
    }

    /// <summary>The task is done, and the next one of a series stands beside it.</summary>
    private void CompleteTask(Dictionary<string, JsonObject> all, JsonObject item)
    {
        item["completedDateTime"] = new JsonObject { ["dateTime"] = "2026-12-30T07:00:00.0000000", ["timeZone"] = "UTC" };
        if (item["recurrence"] is not JsonObject recurrence)
        {
            return;
        }

        var next = (JsonObject)item.DeepClone();
        var days = (int)recurrence["pattern"]!["interval"]! * ((string?)recurrence["pattern"]!["type"] == "weekly" ? 7 : 1);
        next["dueDateTime"]!["dateTime"] = DateTime.Parse((string)item["dueDateTime"]!["dateTime"]!, CultureInfo.InvariantCulture).AddDays(days).ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture);
        (next["status"], next["completedDateTime"]) = ("notStarted", null);
        next.Remove(Mark);
        StoreEntry(all, (string)item["in"]!, next);
        item["recurrence"] = null;
    }

    private (int, object?) ChangeStep(JsonObject task, HttpRequest request, string[] path, JsonObject? body)
    {
        var steps = (JsonArray)task["checklistItems"]!;
        var step = steps.OfType<JsonObject>().FirstOrDefault(step => path.Length == 1 && (string?)step["id"] == path[0]);
        if (step is null && request.Method != "POST")
        {
            return (404, "ErrorItemNotFound");
        }

        TouchEntry(task);
        if (request.Method == "DELETE")
        {
            steps.Remove(step);
            return (204, null);
        }

        if (step is null)
        {
            steps.Add(step = new() { ["id"] = $"step-{++_version}", ["isChecked"] = false });
        }

        foreach (var (name, value) in body!)
        {
            step[name] = value?.DeepClone();
        }

        return (request.Method == "POST" ? 201 : 200, step.DeepClone());
    }

    private static (int, object?)? CheckLimits(JsonObject body) =>
        (body["emailAddresses"] as JsonArray)?.Count > 3 || (body["homePhones"] as JsonArray)?.Count > 2 || (body["businessPhones"] as JsonArray)?.Count > 2 ? (400, "ErrorInvalidRequest") : null;

    private static bool HasMark(JsonObject item, HttpRequest request) =>
        request.Query["$filter"].ToString() is not { Length: > 0 } filter || (item[Mark] is JsonArray { Count: 1 } marks && filter == $"{Mark}/Any(ep: ep/id eq '{marks[0]!["id"]}' and ep/value eq '{marks[0]!["value"]}')");

    private JsonObject StoreEntry(Dictionary<string, JsonObject> all, string place, JsonObject body)
    {
        var item = (JsonObject)body.DeepClone();
        (item["id"], item["in"], item["createdDateTime"]) = ($"entry-{++_version}_=", place, "2026-12-01T08:00:00Z");
        TouchEntry(item);
        return all[(string)item["id"]!] = item;
    }

    private void TouchEntry(JsonObject item) => (item["changeKey"], item["@odata.etag"], item["lastModifiedDateTime"]) = ($"version-{++_version}", $"W/\"{_version}\"", "2026-12-02T08:00:00Z");

    private static JsonObject Complete(JsonObject task)
    {
        var item = (JsonObject)task.DeepClone();
        item["status"] ??= "notStarted";
        item["importance"] ??= "normal";
        item["isReminderOn"] ??= false;
        item["body"] ??= new JsonObject { ["contentType"] = "text", ["content"] = "" };
        item["checklistItems"] ??= new JsonArray();
        return item;
    }

    private static JsonObject ShowEntry(JsonObject stored, HttpRequest request)
    {
        var item = (JsonObject)stored.DeepClone();
        foreach (var name in new[] { "in", "picture", Mark }.Concat(request.Query["$expand"] == "checklistItems" ? [] : ["checklistItems"]).Concat(stored.ContainsKey("title") && stored.ContainsKey("status") ? ["changeKey"] : ["@odata.etag"]))
        {
            item.Remove(name);
        }

        return Select(item, request);
    }

    private static JsonObject NewList(string id, string name, string wellKnown) => new() { ["id"] = id, ["displayName"] = name, ["isOwner"] = true, ["isShared"] = false, ["wellknownListName"] = wellKnown };
}
