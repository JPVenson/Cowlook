using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed class InvitationService(
    IMessageListService messages, IMessageContentService contents, IMessageReader reader, IFolderRepository folders, ICalendarRepository calendars,
    ICalendarItemRepository items, IGroupwareAccountRepository groupware, IAccountRepository accounts, MailServers servers, IGroupwareEngine engine, CalendarObjectWriter writer, EventService events,
    Model.ICalendarObjectParser parser, Model.ICalendarObjectEditor editor, ObjectIndexer objects) : IInvitationService
{
    /// <summary>The calendar part of a mail is small (D-111).</summary>
    private const int MaxBytes = 256 * 1024;
    private const int MaxConflicts = 5;

    public async Task<InvitationCard> GetAsync(PrincipalScope scope, Guid messageId, string zone, CancellationToken cancellationToken)
    {
        var display = GroupwareInput.ToZone(zone, "zone");
        return await DescribeAsync(scope, await ReadAsync(scope, messageId, cancellationToken), display, cancellationToken);
    }

    public async Task<InvitationCard> AnswerAsync(PrincipalScope scope, Guid messageId, InvitationAnswerRequest request, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(request.Zone);
        var message = await ReadAsync(scope, messageId, cancellationToken);
        if (!message.CanAct || message is not { Method: "REQUEST", Item: not null } || message.IsOlder || message.ClaimsToBeMine || message.HasOtherOrganizer || (message.Stored is null ? message.MyAddress is null : AddressIn(message) is null))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "This message cannot be answered.");
        }

        await StoreAsync(scope, message, request.CalendarId, GroupwareInput.ToValue<Model.ResponseStatus>(request.Response), zone, cancellationToken);
        return await GetAsync(scope, messageId, request.Zone, cancellationToken);
    }

    public async Task<InvitationCard> ApplyAsync(PrincipalScope scope, Guid messageId, InvitationApplyRequest request, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(request.Zone);
        var message = await ReadAsync(scope, messageId, cancellationToken);
        if (message is { CanAct: true, Item: { } item })
        {
            switch (request.Change)
            {
                case "add" when message is { Method: "REQUEST", Stored: null, ClaimsToBeMine: false } or { Method: "PUBLISH", Stored: null }:
                case "update" when message is { Method: "REQUEST", Stored: not null, IsNewer: true, ClaimsToBeMine: false, HasOtherOrganizer: false }:
                    await StoreAsync(scope, message, request.CalendarId, null, zone, cancellationToken);
                    break;
                case "reply" when await CanRecordAsync(message, cancellationToken):
                    await RecordReplyAsync(scope, message, zone, cancellationToken);
                    break;
                case "cancel" when message is { Method: "CANCEL", Stored: { } stored, StoredItem: not null, ComesFromParticipant: true } && item.Sequence >= message.StoredItem!.Sequence:
                    var cancelled = new Model.EventPatch { Status = Model.EventStatus.Cancelled };
                    await ChangeAsync(scope, message, stored, zone, (raw, context) => message.Key is { } key
                        ? editor.UpdateEventOccurrence(raw, key, cancelled, context)
                        : editor.UpdateEvent(raw, cancelled, Model.ExceptionHandling.Fail, context), cancellationToken);
                    break;
                case "time" when message.SuggestsTime:
                    // As if the person had changed the time in the calendar, so everybody else learns of it in the same way.
                    var (start, end) = (InZoneOf(item.Start, message.StoredItem!.Start), InZoneOf(item.End, message.StoredItem.Start));
                    await events.ChangeAsync(scope, message.Stored!.Id.Value, new(new() { Start = CalendarTimeDto.From(start).ToContract(), End = CalendarTimeDto.From(end).ToContract() }, request.Zone,
                        message.Key is null ? "all" : "this", message.Key, Exceptions: "shift"), null, cancellationToken);
                    break;
                default:
                    // It has been done before, or it does not fit. The card shows how things are.
                    break;
            }
        }

        return await GetAsync(scope, messageId, request.Zone, cancellationToken);
    }

    public async Task<PreparedProposal> ProposeAsync(PrincipalScope scope, TimeProposal proposal, CancellationToken cancellationToken)
    {
        GroupwareInput.ToZone(proposal.Zone, "proposal/zone");
        var times = GroupwareInput.ToTimes(proposal.Start, proposal.End, "/proposal");
        AccountScope account;
        GroupwareAccountDto info;
        string text;
        string? key;
        Model.CalendarEvent? item;
        if (proposal.EventId is { } id)
        {
            var stored = await items.FindAsync(scope, new(id), cancellationToken) is { IsTask: false } found ? found : throw new ResourceNotFoundException("event");
            account = new(scope.PrincipalId, stored.AccountId);
            info = await groupware.FindAsync(account, cancellationToken) ?? throw new ResourceNotFoundException("account");
            (text, key, item) = (stored.Raw, proposal.OccurrenceKey, EventService.FindItem(objects.Parse(stored.Raw), proposal.OccurrenceKey));
        }
        else if (proposal.InvitationMessageId is { } messageId)
        {
            var message = await ReadAsync(scope, messageId, cancellationToken);
            (account, info, text, key, item) = (message.Account, message.Info, message.Text, message.Key, message is { Method: "REQUEST", IsOlder: false } ? message.Item : null);
        }
        else
        {
            throw GroupwareRefusedException.Invalid("/proposal", "Which meeting is meant?");
        }

        if (item is not { Organizer: { } organizer } || Model.MyParticipation.Of(item, info.UserAddresses) is not { Role: Model.ParticipationRole.Attendee, Address: { } address })
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "Only somebody who is invited can suggest another time.");
        }

        return new(account, address, new(organizer.Name, organizer.Address),
            CalendarObjectWriter.Edit(() => editor.CreateProposal(text, key, address, times, writer.ContextFor(info)), "/proposal"));
    }

    /// <summary>The suggestion may be written in the zone of the attendee. The meeting stays in its own.</summary>
    private static Model.EventTime InZoneOf(Model.EventTime time, Model.EventTime stored) => stored is { Kind: Model.TimeKind.Zoned, Zone: { } zone } && time.Kind is Model.TimeKind.Zoned or Model.TimeKind.Utc
        ? stored.WithLocal(time.CoarseInstant.InZone(zone).LocalDateTime) : time;

    /// <summary>The address under which the person takes part, in the message or in the calendar.</summary>
    private static string? AddressIn(InvitationMessage message) => message.IsNewer || message.StoredItem is null
        ? message.MyAddress : Model.MyParticipation.Of(message.StoredItem, message.Info.UserAddresses).Address;

    private async Task StoreAsync(
        PrincipalScope scope, InvitationMessage message, Guid? calendarId, Model.ResponseStatus? answer, DateTimeZone zone, CancellationToken cancellationToken)
    {
        if (message.Stored is not { } stored)
        {
            var calendar = await ChooseCalendarAsync(scope, message.Account, calendarId, cancellationToken);
            var id = CalendarItemId.New();
            await engine.RunAsync(message.Account, async (providers, services) =>
            {
                var text = CalendarObjectWriter.Edit(() => ToStoredText(message, calendar, zone, answer), "/response");
                await writer.StoreNewAsync(providers, services, calendar, id, id.Value.ToString("D"), text, message.Info);
                return true;
            }, cancellationToken);
            if (answer is { } given && message.MyAddress is { } address && await items.FindAsync(scope, id, cancellationToken) is { } created)
            {
                // The server may have stored the event in the meantime by itself. Then it has no answer yet.
                await ChangeAsync(scope, message, created, zone, (raw, context) => editor.SetResponse(raw, null, address, given, context), cancellationToken);
            }

            return;
        }

        if (!message.IsNewer)
        {
            if (answer is { } given && AddressIn(message) is { } address)
            {
                await ChangeAsync(scope, message, stored, zone, (raw, context) => editor.SetResponse(raw, message.Key, address, given, context), cancellationToken);
            }

            return;
        }

        var mine = message.MyAddress;
        var before = Model.MyParticipation.Of(message.StoredItem!, message.Info.UserAddresses).Response;

        // The server writes to the organiser only if the answer changes. After an update the same answer is a new one (architecture/09, 10.4).
        var isRepeated = answer is not null && answer == before && message.Info.Replies == Model.SchedulingMode.Server;
        var first = isRepeated ? Model.ResponseStatus.NeedsAction : answer ?? before;
        var target = (await calendars.ListAsync(scope, cancellationToken)).Single(calendar => calendar.Id == stored.CalendarId);
        await ChangeAsync(scope, message, stored, zone, (raw, context) =>
        {
            if (message.Key is not { } key || objects.Parse(raw).Main is null)
            {
                return ToStoredText(message, target, zone, mine is null ? null : first);
            }

            var changed = editor.MergeOccurrences(raw, ToStoredText(message, target, zone, null), context);
            return mine is null ? changed : editor.SetResponse(changed, key, mine, first, context);
        }, cancellationToken);
        if (isRepeated && mine is not null)
        {
            await ChangeAsync(scope, message, stored, zone, (raw, context) => editor.SetResponse(raw, message.Key, mine, answer!.Value, context), cancellationToken);
        }
    }

    private string ToStoredText(InvitationMessage message, CalendarDto calendar, DateTimeZone zone, Model.ResponseStatus? answer)
    {
        // An event that is no invitation is a note to the reader, and nobody takes part in it.
        var text = editor.TakeFromMessage(message.Text, keepsPeople: message is { Method: "REQUEST", ClaimsToBeMine: false });
        text = calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.FloatingTimes) ? text : editor.ResolveFloatingTimes(text, zone);
        return answer is { } given && message.MyAddress is { } address ? editor.SetResponse(text, null, address, given, writer.ContextFor(message.Info)) : text;
    }

    private async Task<CalendarDto> ChooseCalendarAsync(PrincipalScope scope, AccountScope account, Guid? wanted, CancellationToken cancellationToken)
    {
        var known = (await calendars.ListAsync(scope, cancellationToken)).Where(calendar => calendar.AccountId == account.AccountId).ToList();
        if (wanted is { } id)
        {
            // An answer has to reach the organiser, and only the server of the mailbox is known to see to that.
            var chosen = known.Find(calendar => calendar.Id.Value == id) ?? throw new ResourceNotFoundException("calendar");
            return chosen.Listed.Kind != Model.CalendarKind.External ? chosen
                : throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "An invitation belongs into a calendar of the mailbox.");
        }

        var usable = known.Where(calendar => calendar.Listed.Contents.HasFlag(Model.CalendarContents.Events) && calendar.Listed.CanAnswer()).ToList();
        return usable.Find(calendar => calendar.Preference.IsDefault) ?? usable.Find(calendar => calendar.Listed.IsServerDefault) ?? usable.FirstOrDefault()
            ?? throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "There is no calendar to store the event in.");
    }

    private Task<CalendarObjectDto?> ChangeAsync(PrincipalScope scope, InvitationMessage message, CalendarObjectDto stored, DateTimeZone zone, Func<string, Model.EditContext, string?> edit, CancellationToken cancellationToken) =>
        writer.UpdateAsync(message.Account, stored.Id, null, zone, edit, (_, _) => false, async (services, current) => new(Event: await events.DescribeAsync(
            services.GetRequiredService<ICalendarRepository>(), services.GetRequiredService<IGroupwareAccountRepository>(), scope, current, null, zone, CancellationToken.None)), cancellationToken);

    /// <summary>An answer counts if it comes from the attendee, belongs to this version of the meeting, and is the newest one of that person.</summary>
    private async Task<bool> CanRecordAsync(InvitationMessage message, CancellationToken cancellationToken) =>
        message is { Method: "REPLY", IsOrganizer: true, ComesFromParticipant: true, Stored.Uid: { } uid, Replying: { } replying, Item: { } item } && item.Sequence >= message.StoredItem!.Sequence
        && (await items.FindReplyTimeAsync(message.Account, uid, message.Key ?? "", UidKey.From(replying.Address.ToLowerInvariant()), cancellationToken) is not { } newest
            || item.StampedAt?.ToDateTimeOffset() is not { } writtenAt || writtenAt >= newest);

    private async Task RecordReplyAsync(PrincipalScope scope, InvitationMessage message, DateTimeZone zone, CancellationToken cancellationToken)
    {
        var replying = message.Replying!;
        var address = message.StoredItem!.Attendees.First(attendee => attendee.Address.Equals(replying.Address, StringComparison.OrdinalIgnoreCase)).Address;
        await ChangeAsync(scope, message, message.Stored!, zone, (raw, context) => editor.SetResponse(raw, message.Key, address, replying.Response, context), cancellationToken);
        if (message.Item!.StampedAt is { } writtenAt)
        {
            await items.SetReplyTimeAsync(message.Account, message.Stored!.Uid!, message.Key ?? "", UidKey.From(address.ToLowerInvariant()), writtenAt.ToDateTimeOffset(), cancellationToken);
        }
    }

    private async Task<InvitationMessage> ReadAsync(PrincipalScope scope, Guid messageId, CancellationToken cancellationToken)
    {
        var detail = await messages.FindAsync(scope, messageId, cancellationToken) ?? throw new ResourceNotFoundException("message");
        var text = await ReadPartAsync(scope, messageId, cancellationToken) ?? throw new ResourceNotFoundException("invitation");

        // The calendars belong to the mailbox the message came to. If it has none, the event can be put into the own ones, but their server answers for its own addresses only.
        var known = await accounts.ListAsync(scope, cancellationToken);
        var own = known.First(account => account.BackEndId == servers.Own.Id).Scope;
        var account = known.First(account => account.Id.Value == detail.Summary.AccountId) is var place && servers.Find(place.BackEndId)?.HasCalendars == true ? place.Scope : own;
        var info = await groupware.FindAsync(account, cancellationToken);
        if (info is null && account != own)
        {
            // Its calendars have never been read, perhaps because the password is good for mail only.
            (account, info) = (own, await groupware.FindAsync(own, cancellationToken));
        }

        info ??= new([], null, Model.SchedulingMode.None, Model.SchedulingMode.None, false);
        var role = (await folders.FindAsync(scope, new(detail.Summary.FolderId), cancellationToken))?.Role;
        var content = parser.Parse(text, Model.ParseLimits.Mail);
        var item = content.Events.FirstOrDefault(part => part.RecurrenceId is null) ?? content.Events.FirstOrDefault();
        var key = item?.RecurrenceId is null ? null : ObjectIndexer.KeyOf(item);
        var stored = item is null || info.UserAddresses.Count == 0 ? null : await FindStoredAsync(scope, account, item.Uid, cancellationToken);
        return new(detail, account, info, role is not (FolderRoles.Junk or FolderRoles.Trash or FolderRoles.Drafts or FolderRoles.Sent), text, content.Method ?? "", item, key, stored,
            stored is null ? null : EventService.FindItem(objects.Parse(stored.Raw), key));
    }

    /// <summary>A copy in a calendar that comes from elsewhere is not the one the message is about.</summary>
    private async Task<CalendarObjectDto?> FindStoredAsync(PrincipalScope scope, AccountScope account, string uid, CancellationToken cancellationToken)
    {
        var found = (await items.FindByUidAsync(account, UidKey.From(uid), cancellationToken)).Where(entry => !entry.IsTask).ToList();
        if (found.Count == 0)
        {
            return null;
        }

        var added = (await calendars.ListAsync(scope, cancellationToken)).Where(calendar => CalendarSourceKey.FindSource(calendar.Listed.RemoteKey) is not null).Select(calendar => calendar.Id).ToHashSet();
        return found.Find(entry => !added.Contains(entry.CalendarId));
    }

    private async Task<string?> ReadPartAsync(PrincipalScope scope, Guid messageId, CancellationToken cancellationToken)
    {
        await using var raw = (await contents.OpenRawAsync(scope, messageId, cancellationToken)).Content;
        if (reader.Read(raw).Invitation is not { } marker || reader.OpenPart(raw, marker.PartId) is not { } part)
        {
            return null;
        }

        await using (part)
        {
            var buffer = new byte[MaxBytes + 1];
            var length = await part.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);

            // Too much is cut and then cannot be read, which is what the card says.
            return Encoding.UTF8.GetString(buffer, 0, Math.Min(length, MaxBytes)).TrimStart('\uFEFF').Replace("\0", "", StringComparison.Ordinal);
        }
    }

    private async Task<InvitationCard> DescribeAsync(PrincipalScope scope, InvitationMessage message, DateTimeZone zone, CancellationToken cancellationToken)
    {
        if (message.Item is not { } item)
        {
            return new("unreadable", "new");
        }

        var method = message.Method switch { "REQUEST" => "request", "CANCEL" => "cancel", "REPLY" => "reply", "COUNTER" => "counter", _ => "other" };
        var isInvited = message.MyAddress is not null;
        var response = message.StoredItem is { } stored ? Model.MyParticipation.Of(stored, message.Info.UserAddresses) is { Address: not null } me ? me.Response : (Model.ResponseStatus?)null
            : isInvited ? Model.ResponseStatus.NeedsAction : null;
        var (state, actions, appliesOnOpen) = method switch
        {
            "request" when message.StoredItem is null => ("new", message.ClaimsToBeMine ? [] : isInvited ? ["respond"] : ["add"], false),
            "request" when message.IsOrganizer => ("current", ["show"], false),
            "request" when message.ClaimsToBeMine || message.HasOtherOrganizer => ("foreignSender", ["show"], false),
            "request" when message.IsOlder => ("outdated", ["show"], false),
            "request" when message.IsNewer => ("updated", [.. isInvited ? ["respond"] : Array.Empty<string>(), .. message.Changes.Contains("time") && isInvited ? Array.Empty<string>() : ["update"], "show"], false),
            "request" => ("current", response is null ? ["show"] : ["respond", "show"], false),
            "cancel" when message.StoredItem is null => ("new", [], false),
            "cancel" when !message.ComesFromParticipant => ("foreignSender", [], false),
            "cancel" when item.Sequence < message.StoredItem.Sequence => ("outdated", ["show"], false),
            "cancel" when message.StoredItem.Status == Model.EventStatus.Cancelled => ("current", ["remove", "show"], false),
            "cancel" => ("updated", ["remove", "show"], true),
            "reply" when message.StoredItem is null => ("new", [], false),
            "reply" when !message.ComesFromParticipant || !message.IsOrganizer => ("foreignSender", [], false),
            "reply" when !await CanRecordAsync(message, cancellationToken) => ("outdated", ["show"], false),
            "reply" when message.StoredItem.Attendees.Any(person => person.Address.Equals(message.Replying!.Address, StringComparison.OrdinalIgnoreCase) && person.Response == message.Replying.Response) =>
                ("current", ["show"], false),
            "reply" => ("updated", ["show"], true),
            "counter" when message.StoredItem is null => ("new", [], false),
            "counter" when !message.IsOrganizer || !message.ComesFromParticipant => ("foreignSender", [], false),

            // Whoever has taken it over has made a newer version of the meeting, so the time counts before the number.
            "counter" when !message.Changes.Contains("time") => ("current", ["show"], false),
            "counter" when item.Sequence < message.StoredItem.Sequence => ("outdated", ["show"], false),
            "counter" when message.SuggestsTime => ("updated", ["take", "show"], false),
            _ when message.Method == "PUBLISH" && message.StoredItem is null => ("new", ["add"], false),
            _ => (message.StoredItem is null ? "new" : "current", message.StoredItem is null ? [] : new[] { "show" }, false)
        };
        var (start, end) = (CalendarTimeDto.From(item.Start), CalendarTimeDto.From(item.End));
        return new(method, state, item.Title, item.Location, item.Description, start.ToContract(), end.ToContract(), start.ToDisplay(zone), end.ToDisplay(zone),
            item.Start.Kind == Model.TimeKind.Date, item.Recurrence.ToContract(), item.Organizer is { } organizer ? new(organizer.Name, organizer.Address) : null,
            [.. item.Attendees.Select(attendee => attendee.ToSummary(message.Info.UserAddresses))], isInvited, response?.ToName(), message.Stored?.Id.Value, message.Key,
            message.Stored?.CalendarId.Value, state == "updated" ? message.Changes : [], DescribeAttendee(message),
            (method == "request" && state is not "outdated") || message.SuggestsTime ? await FindConflictsAsync(scope, item, zone, cancellationToken) : [],
            message.CanAct ? actions : [], message.CanAct && appliesOnOpen, message.Info.Replies == Model.SchedulingMode.Server,
            message.SuggestsTime ? CalendarTimeDto.From(message.StoredItem!.Start).ToDisplay(zone) : null, message.SuggestsTime ? CalendarTimeDto.From(message.StoredItem!.End).ToDisplay(zone) : null);
    }

    /// <summary>Many servers leave the names out. The sender of the message has one, if it is the same person.</summary>
    private static AttendeeSummary? DescribeAttendee(InvitationMessage message) => message.Replying?.ToSummary(message.Info.UserAddresses) is not { } attendee ? null
        : attendee is { Name: null } && message.ComesFromParticipant ? attendee with { Name = message.Message.Summary.From?.Name } : attendee;

    private async Task<IReadOnlyList<EventSummary>> FindConflictsAsync(PrincipalScope scope, Model.CalendarEvent item, DateTimeZone zone, CancellationToken cancellationToken)
    {
        var (start, end) = (item.Start.ToInstant(zone), item.End.ToInstant(zone));
        var visible = (await calendars.ListAsync(scope, cancellationToken)).Where(calendar => calendar.Preference.IsVisible).ToDictionary(calendar => calendar.Id);
        if (end <= start || end - start > Duration.FromDays(60))
        {
            return [];
        }

        var uid = UidKey.From(item.Uid);
        var (rows, _) = await events.ListAsync(scope, visible.Keys, new(start, end), zone, cancellationToken);
        return [.. rows.Where(row => row.Uid != uid && !EventService.IsDeclined(row.Summary) && row.Summary.Status != Model.EventStatus.Cancelled && row.Summary.ShowAs != Model.ShowAs.Free)
            .Select(row => row.ToSummary(visible[row.CalendarId], zone)).OrderBy(row => row.DisplayStart, StringComparer.Ordinal).Take(MaxConflicts)];
    }
}
