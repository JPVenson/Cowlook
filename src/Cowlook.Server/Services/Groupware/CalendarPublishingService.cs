using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;
using Microsoft.Extensions.Caching.Memory;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed partial class CalendarPublishingService(
    ICalendarPublicationRepository publications, ICalendarRepository calendars, GroupwareStore store, IGroupwareEngine engine, PublicationProtector protector, PublishingOptions options, HostingOptions hosting,
    IServiceScopeFactory scopes, Model.ICalendarFileWriter writer, Model.ICalendarObjectEditor editor, ObjectIndexer objects, ComposeFiles files, IMemoryCache cache, TimeProvider clock, ILogger<CalendarPublishingService> logger)
    : ICalendarPublishingService
{
    private const int PageSize = 500;

    /// <summary>What is longer over interests nobody who follows a calendar.</summary>
    private static readonly Duration LookBack = Duration.FromDays(90);

    /// <summary>The owner may not have been here for weeks. Then the calendar server is asked first, but nobody waits long for that.</summary>
    private static readonly TimeSpan Freshness = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan NoteEvery = TimeSpan.FromHours(1);

    public async Task<CalendarPublication> GetAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken)
    {
        var calendar = await FindAsync(scope, calendarId, cancellationToken);
        return Describe((await publications.ListAsync(scope, cancellationToken)).FirstOrDefault(publication => publication.CalendarId == calendar.Id));
    }

    public async Task<CalendarPublication> PublishAsync(PrincipalScope scope, Guid calendarId, CalendarPublicationRequest request, CancellationToken cancellationToken)
    {
        var calendar = await FindAsync(scope, calendarId, cancellationToken);
        if (!options.Calendars || !IsPublishable(calendar))
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "This calendar cannot be published.");
        }

        var before = (await publications.ListAsync(scope, cancellationToken)).FirstOrDefault(publication => publication.CalendarId == calendar.Id);
        var secret = before is null || request.IsRenewed ? null : protector.TryUnprotect(before.ProtectedSecret);
        secret ??= OneTimeSecret.Create().ToLowerInvariant();
        var publication = new CalendarPublicationDto(new(scope.PrincipalId, calendar.AccountId), calendar.Id, OneTimeSecret.Hash(secret), protector.Protect(secret), request.Detail, request.Language,
            before?.CreatedAt ?? clock.GetUtcNow(), before?.ReadAt);
        await store.ChangeAsync(publication.Account, StateTypes.Calendar, null, _ => publications.PutAsync(publication, cancellationToken), cancellationToken);
        LogPublished(calendar.Id.Value, request.Detail);
        return Describe(publication);
    }

    public async Task WithdrawAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken)
    {
        var calendar = await FindAsync(scope, calendarId, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, calendar.AccountId);
        await store.ChangeAsync(account, StateTypes.Calendar, null, _ => publications.DeleteAsync(account, calendar.Id, cancellationToken), cancellationToken);
    }

    public async Task<PublishedCalendar?> ReadAsync(string secret, string? knownVersion, CancellationToken cancellationToken)
    {
        if (!options.Calendars || secret.Length != OneTimeSecret.Length || await publications.FindBySecretAsync(OneTimeSecret.Hash(secret), cancellationToken) is not { } publication)
        {
            return null;
        }

        // Whoever asks is nobody. From here on this is the business of the owner, and sees only their account.
        var services = scopes.CreateAsyncScope();
        try
        {
            var owner = new PrincipalScope(publication.Account.PrincipalId);
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(publication.Account));
            var known = services.ServiceProvider.GetRequiredService<ICalendarRepository>();
            var calendar = (await known.ListAsync(owner, cancellationToken)).FirstOrDefault(calendar => calendar.Id == publication.CalendarId);
            if (calendar is null || !IsPublishable(calendar))
            {
                return null;
            }

            var now = clock.GetUtcNow();
            await TryRefreshAsync(publication.Account, cancellationToken);

            if (publication.ReadAt is not { } last || now - last > NoteEvery)
            {
                await services.ServiceProvider.GetRequiredService<ICalendarPublicationRepository>().NoteReadAsync(publication.Account, publication.CalendarId, now, cancellationToken);
            }

            var tokens = (await services.ServiceProvider.GetRequiredService<IStateService>().GetAsync(owner, cancellationToken)).Accounts[publication.Account.AccountId.Value];
            var version = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{tokens[StateTypes.Event]}|{calendar.Name}|{publication.Detail}|{publication.Language}|{now:yyyyMMdd}")))[..24];
            if (version == knownVersion)
            {
                return new(version, null);
            }

            var items = services.ServiceProvider.GetRequiredService<ICalendarItemRepository>();
            var info = await services.ServiceProvider.GetRequiredService<IGroupwareAccountRepository>().FindAsync(publication.Account, cancellationToken);
            var target = files.CreateTemporary();
            try
            {
                await writer.WriteAsync(target, calendar.Name, ReadAsync(items, publication, info?.UserAddresses ?? [], secret, cancellationToken), leaveOut: null, cancellationToken);
                await target.FlushAsync(cancellationToken);
                target.Position = 0;
                return new(version, new(target, FileNames.Clean($"{calendar.Name}.ics")));
            }
            catch
            {
                await target.DisposeAsync();
                throw;
            }
        }
        finally
        {
            await services.DisposeAsync();
        }
    }

    /// <summary>What belongs to others is theirs to publish.</summary>
    internal static bool IsPublishable(CalendarDto calendar) => calendar.Listed is { Kind: Model.CalendarKind.Own } listed && listed.Contents.HasFlag(Model.CalendarContents.Events);

    private async IAsyncEnumerable<string> ReadAsync(
        ICalendarItemRepository items, CalendarPublicationDto publication, IReadOnlyList<string> addresses, string secret, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var now = Instant.FromDateTimeOffset(clock.GetUtcNow());
        var context = new Model.EditContext(now, addresses);
        var wanted = publication.Detail switch { "everything" => Model.CopyDetail.Everything, "titles" => Model.CopyDetail.Titles, _ => Model.CopyDetail.Busy };
        var busy = publication.Language == "de" ? "Belegt" : "Busy";
        CalendarItemId? last = null;
        while (await items.ListTextsAsync(publication.Account, publication.CalendarId, last, PageSize, cancellationToken) is { Count: > 0 } page)
        {
            foreach (var item in page.Where(item => !item.IsTask))
            {
                if (TryCopy(item, wanted, busy, secret, context, addresses, now) is { } text)
                {
                    yield return text;
                }
            }

            last = page[^1].Id;
        }
    }

    private string? TryCopy(CalendarObjectDto item, Model.CopyDetail wanted, string busy, string secret, Model.EditContext context, IReadOnlyList<string> addresses, Instant now)
    {
        var content = objects.Parse(item.Raw);
        if (content.Events.FirstOrDefault() is not { } first || (!content.IsRecurring && content.Events.All(each => each.End.ToInstant(DateTimeZone.Utc) < now - LookBack))
            || first.Status == Model.EventStatus.Cancelled || EventService.IsDeclined(ObjectIndexer.Summarize(first, addresses)))
        {
            return null;
        }

        // One private occurrence makes the whole series private. Otherwise its title would stand in all the others.
        var detail = content.Events.Any(each => each.Classification != Model.Classification.Normal) ? Model.CopyDetail.Busy : wanted;
        if (detail == Model.CopyDetail.Busy && content.Events.All(each => each.ShowAs == Model.ShowAs.Free))
        {
            return null;
        }

        try
        {
            // The name other programs know it by can say where it comes from, or let somebody find it elsewhere.
            var uid = detail == Model.CopyDetail.Everything ? null : Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(first.Uid)))[..32];
            return editor.CreateCopy(item.Raw, null, context, detail, busy, uid);
        }
        catch (Model.CalendarEditException)
        {
            return null;
        }
    }

    private async Task TryRefreshAsync(AccountScope account, CancellationToken cancellationToken)
    {
        var key = (nameof(CalendarPublishingService), account);
        if (cache.TryGetValue(key, out _))
        {
            return;
        }

        cache.Set(key, true, Freshness);
        try
        {
            await engine.SynchronizeAsync(account, CancellationToken.None).WaitAsync(LongestWait, clock, cancellationToken);
        }
        catch (Exception exception) when (exception is TimeoutException or ProviderException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Then what is known has to do.
        }
    }

    private CalendarPublication Describe(CalendarPublicationDto? publication) => publication is not null && options.Calendars && protector.TryUnprotect(publication.ProtectedSecret) is { } secret
        ? new($"{hosting.PublicUrl}publish/{secret}.ics", publication.Detail, publication.ReadAt) : new(null, publication?.Detail ?? "busy");

    private async Task<CalendarDto> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(calendar => calendar.Id.Value == id) ?? throw new ResourceNotFoundException("calendar");

    [LoggerMessage(728, LogLevel.Information, "Calendar {CalendarId} is published: {Detail}.")]
    private partial void LogPublished(Guid calendarId, string detail);
}
