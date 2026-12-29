using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Moves events and tasks into another calendar. Between two accounts there is only making a copy and deleting the original (architecture/09,
/// 9.4a). The copy comes first, so that nothing is lost if the way is interrupted.
/// </summary>
internal sealed class CalendarTransfer(
    ICalendarRepository calendars, ICalendarItemRepository items, IGroupwareEngine engine, CalendarObjectWriter writer, ObjectIndexer objects, Model.ICalendarObjectEditor editor)
{
    /// <returns>The object where it is now.</returns>
    public async Task<CalendarObjectDto> MoveAsync(PrincipalScope scope, Guid id, bool isTask, ItemMoveRequest request, CancellationToken cancellationToken)
    {
        var known = await calendars.ListAsync(scope, cancellationToken);
        var target = known.FirstOrDefault(calendar => calendar.Id.Value == request.CalendarId) ?? throw new ResourceNotFoundException("calendar");
        if (await items.FindAsync(scope, new(id), cancellationToken) is not { } item || item.IsTask != isTask)
        {
            // Sent once more after a lost answer.
            return request.NewId is { } expected && await items.FindAsync(scope, new(expected), cancellationToken) is { } arrived && arrived.CalendarId == target.Id && arrived.IsTask == isTask
                ? arrived : throw new ResourceNotFoundException("calendar item");
        }

        return item.AccountId == target.AccountId
            ? await writer.MoveAsync(new(scope.PrincipalId, item.AccountId), item.Id, target.Id, cancellationToken)
            : await CarryAsync(scope, item, known.Single(calendar => calendar.Id == item.CalendarId), target, request, cancellationToken);
    }

    private async Task<CalendarObjectDto> CarryAsync(PrincipalScope scope, CalendarObjectDto item, CalendarDto source, CalendarDto target, ItemMoveRequest request, CancellationToken cancellationToken)
    {
        var content = objects.Parse(item.Raw);
        if (content.Events.Any(part => part.Attendees.Count != 0) || content.Tasks.Any(part => part.Attendees.Count != 0))
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "A meeting stays with the mailbox it was arranged for, because its server would cancel it.");
        }

        if (!source.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.WriteEvents) || !target.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.WriteEvents))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The calendar is read-only.");
        }

        if (!target.Listed.Contents.HasFlag(item.IsTask ? Model.CalendarContents.Tasks : Model.CalendarContents.Events))
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "The calendar does not take such entries.");
        }

        var zone = request.Zone is { } name ? GroupwareInput.ToZone(name) : null;
        var id = new CalendarItemId(request.NewId ?? Guid.CreateVersion7());
        var copy = await engine.RunAsync(new(scope.PrincipalId, target.AccountId), (providers, services) => StoreAsync(providers, services, content, item.Raw, target, id, zone), cancellationToken);
        try
        {
            await DeleteAsync(scope, item, GroupwareMapping.ToEtag(item.Change));
        }
        catch (GroupwareRefusedException exception) when (exception.Code == ProblemCodes.StateMismatch)
        {
            // Somebody has changed the original in between, so the copy is out of date and goes again.
            await DeleteAsync(scope, copy, null);
            throw;
        }
        catch (ResourceNotFoundException)
        {
            // It was deleted in between. Here it is where the person wants it.
        }

        return copy;
    }

    private async Task<CalendarObjectDto> StoreAsync(
        IGroupwareProviders providers, IServiceProvider services, Model.ParsedCalendarObject content, string raw, CalendarDto target, CalendarItemId id, DateTimeZone? zone)
    {
        var account = new AccountScope(services.GetRequiredService<DataScope>().PrincipalId, target.AccountId);
        var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None);

        // Some servers name an organiser although nobody was invited. In the other mailbox that would be somebody else, and the event could not be changed.
        var text = content.Events.Any(part => part.Organizer is not null) ? CalendarObjectWriter.Edit(() => editor.TakeFromMessage(raw, keepsPeople: false), "") : raw;
        text = target.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.FloatingTimes) || zone is null ? text : editor.ResolveFloatingTimes(text, zone);
        var result = await providers.Calendars.CreateAsync(new(target.Listed.RemoteKey, id.Value.ToString("D"), PayloadFormat.ICalendar, text), CancellationToken.None);
        if (result is { Outcome: WriteOutcome.AlreadyExists, Current: { } former } && former.Key.Contains(id.Value.ToString("D"), StringComparison.OrdinalIgnoreCase))
        {
            // From a try that was interrupted. What is in the original now counts. The same event under another name was there before and stays.
            result = await providers.Calendars.UpdateAsync(former with { Raw = text }, CancellationToken.None);
        }

        return result is { Outcome: WriteOutcome.Applied or WriteOutcome.Unconfirmed, Current: { } stored }
            ? await writer.StoreAsync(services, account, target.Id, id, stored, info) : throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
    }

    /// <summary>Once it has begun it runs to its end, even if nobody waits any more.</summary>
    private Task<CalendarObjectDto?> DeleteAsync(PrincipalScope scope, CalendarObjectDto item, string? ifMatch) => writer.UpdateAsync(
        new(scope.PrincipalId, item.AccountId), item.Id, ifMatch, DateTimeZone.Utc, (_, _) => null, (_, _) => true, (_, _) => Task.FromResult(new CurrentState()), CancellationToken.None);
}
