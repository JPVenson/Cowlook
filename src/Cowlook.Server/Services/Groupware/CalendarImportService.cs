using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed class CalendarImportService(
    ICalendarRepository calendars, IGroupwareEngine engine, Model.ICalendarFeedReader reader, Model.ICalendarObjectEditor editor, ObjectIndexer objects, TimeProvider clock) : ICalendarImportService
{
    /// <summary>Other work of the account gets its turn after so many events.</summary>
    private const int ChunkSize = 25;

    private static readonly TimeSpan LongestRun = TimeSpan.FromSeconds(15);

    /// <summary>As much as the reader takes.</summary>
    private static readonly int MaxBytes = Model.ParseLimits.Feed.MaxLength;

    public async Task<CalendarImportResponse> ImportAsync(PrincipalScope scope, Guid calendarId, Stream file, string zone, int start, CancellationToken cancellationToken)
    {
        var display = GroupwareInput.ToZone(zone, "zone");
        var calendar = (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(calendar => calendar.Id.Value == calendarId) ?? throw new ResourceNotFoundException("calendar");
        if (!calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.WriteEvents))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The calendar is read-only.");
        }

        if (!calendar.Listed.Contents.HasFlag(Model.CalendarContents.Events))
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "The calendar does not take events.");
        }

        var items = await ReadAsync(file, cancellationToken);
        var (created, existing, failed, position, started) = (0, 0, 0, Math.Clamp(start, 0, items.Count), clock.GetTimestamp());
        while (position < items.Count && (position == start || clock.GetElapsedTime(started) < LongestRun))
        {
            var chunk = items.Skip(position).Take(ChunkSize).ToList();
            var done = await engine.RunAsync(new(scope.PrincipalId, calendar.AccountId), (providers, services) => StoreAsync(providers, services, calendar, chunk, display), cancellationToken);
            (created, existing, failed, position) = (created + done.Created, existing + done.Existing, failed + done.Failed, position + chunk.Count);
        }

        return new(items.Count, created, existing, failed, position < items.Count ? position : null);
    }

    private async Task<IReadOnlyList<Model.CalendarFeedItem>> ReadAsync(Stream file, CancellationToken cancellationToken)
    {
        // An upload may be much larger than a calendar, and this one is held in memory.
        using var content = new MemoryStream();
        var buffer = new byte[81_920];
        while (await file.ReadAsync(buffer, cancellationToken) is > 0 and var length)
        {
            if (content.Length + length > MaxBytes)
            {
                throw new GroupwareRefusedException(ProblemCodes.LimitExceeded, "The calendar is too large.");
            }

            content.Write(buffer, 0, length);
        }

        try
        {
            return reader.Read(content.GetBuffer().AsSpan(0, (int)content.Length)).Items;
        }
        catch (ProviderException exception) when (exception.Kind is ProviderErrorKind.Rejected or ProviderErrorKind.LimitExceeded)
        {
            throw new GroupwareRefusedException(exception.Kind == ProviderErrorKind.Rejected ? ProblemCodes.NoCalendar : ProblemCodes.LimitExceeded, exception.Diagnostic);
        }
    }

    private async Task<(int Created, int Existing, int Failed)> StoreAsync(
        IGroupwareProviders providers, IServiceProvider services, CalendarDto calendar, IReadOnlyList<Model.CalendarFeedItem> chunk, DateTimeZone zone)
    {
        var (store, known) = (services.GetRequiredService<GroupwareStore>(), services.GetRequiredService<ICalendarItemRepository>());
        var account = new AccountScope(services.GetRequiredService<DataScope>().PrincipalId, calendar.AccountId);
        var info = await store.GetAccountAsync(account, CancellationToken.None);
        var (stored, created, existing, failed) = (new List<IndexedObjectDto>(), 0, 0, 0);
        try
        {
            foreach (var item in chunk)
            {
                var content = objects.Parse(item.Raw);
                if (content.Uid is not { Length: > 0 } uid || !content.Events.Any())
                {
                    failed++;
                    continue;
                }

                if ((await known.FindByUidAsync(account, UidKey.From(uid), CancellationToken.None)).Any(other => other.CalendarId == calendar.Id))
                {
                    existing++;
                    continue;
                }

                var result = await TryCreateAsync(providers, calendar, item, content, info, zone);
                if (result?.Current is { } current)
                {
                    stored.Add(objects.Index(current, null, info));
                }

                (created, existing, failed) = result?.Outcome switch
                {
                    WriteOutcome.Applied or WriteOutcome.Unconfirmed => (created + 1, existing, failed),
                    WriteOutcome.AlreadyExists => (created, existing + 1, failed),
                    _ => (created, existing, failed + 1)
                };
            }
        }
        finally
        {
            // What the server has is shown, even if it stops answering in the middle.
            if (stored.Count != 0)
            {
                await store.ApplyAsync(account, calendar.Id, stored, [], null, null, CancellationToken.None);
            }
        }

        return (created, existing, failed);
    }

    /// <returns>Null if the server does not take this one. It may take the next.</returns>
    private async Task<WriteResult?> TryCreateAsync(IGroupwareProviders providers, CalendarDto calendar, Model.CalendarFeedItem item, Model.ParsedCalendarObject content, GroupwareAccountDto info, DateTimeZone zone)
    {
        // The server would write to everybody in a meeting of the person, who only wants to have it in the calendar (D-96).
        var takesPart = content.Events.Any(entry => Model.MyParticipation.Of(entry, info.UserAddresses).Role != Model.ParticipationRole.None);
        try
        {
            var text = editor.TakeFromMessage(item.Raw, keepsPeople: !takesPart);
            text = calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.FloatingTimes) ? text : editor.ResolveFloatingTimes(text, zone);
            return await providers.Calendars.CreateAsync(new(calendar.Listed.RemoteKey, item.Name, PayloadFormat.ICalendar, text), CancellationToken.None);
        }
        catch (Exception exception) when (exception is Model.CalendarEditException
            or ProviderException { Kind: ProviderErrorKind.Rejected or ProviderErrorKind.AlreadyExists or ProviderErrorKind.NotSupported or ProviderErrorKind.LimitExceeded })
        {
            return null;
        }
    }
}
