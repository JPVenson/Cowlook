using System.Data.Common;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

internal sealed partial class CalendarSourceService(
    ICalendarSourceRepository sources, IAccountRepository accounts, MailServers servers, GroupwareStore store, IGroupwareEngine engine, CalendarSourceOpener opener, CalendarSourceProtector protector,
    OutboundGuard guard, IServiceScopeFactory scopes, ObjectIndexer objects, ContactIndexer contacts, TimeProvider clock, ILogger<CalendarSourceService> logger) : ICalendarSourceService
{
    /// <summary>Each of them is asked again and again while the person is here.</summary>
    private const int MaxSources = 20;

    /// <summary>Somebody looks at the dialog meanwhile.</summary>
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(25);

    public async Task<CalendarSourceSummary> CreateAsync(PrincipalScope scope, CalendarSourceCreateRequest request, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == request.AccountId && servers.Find(account.BackEndId)?.HasCalendars == true)?.Scope
            ?? throw new ResourceNotFoundException("account");
        var known = await sources.ListAsync(scope, cancellationToken);
        if (known.FirstOrDefault(source => source.Id == request.Id) is { } existing)
        {
            // The same request again.
            return existing.ToSummary();
        }

        if (known.Count >= MaxSources)
        {
            throw new GroupwareRefusedException(ProblemCodes.LimitExceeded, $"More than {MaxSources} sources are not possible.");
        }

        var kind = GroupwareInput.ToValue<CalendarSourceKind>(request.Kind);
        var access = ReadAccess(kind, request.Address, request.UserName, request.Password, request.Language);
        var name = await CheckAsync(scope, kind, access, cancellationToken);
        var host = access.Address.IsAbsoluteUri && access.Address.Host.Length != 0 ? access.Address.IdnHost : access.Region;
        var now = clock.GetUtcNow();
        var added = new CalendarSourceDto(request.Id, account, kind, request.Name?.Trim() ?? name ?? host, host, access.UserName, protector.Protect(access), new(null, null, now));
        await store.ChangeAsync(account, StateTypes.Calendar, null, _ =>
        {
            sources.Add(added, now);
            return Task.CompletedTask;
        }, cancellationToken);
        await ListAgainAsync(account, cancellationToken);
        return await DescribeAsync(scope, request.Id, cancellationToken);
    }

    public async Task<CalendarSourceSummary> ChangeAsync(PrincipalScope scope, Guid id, CalendarSourceChangeRequest request, CancellationToken cancellationToken)
    {
        var source = await FindAsync(scope, id, cancellationToken);
        if (source.Kind is CalendarSourceKind.Holidays or CalendarSourceKind.Birthdays)
        {
            throw GroupwareRefusedException.Invalid("/address", "This calendar has no address.");
        }

        var before = protector.TryUnprotect(source.ProtectedAccess);
        var access = ReadAccess(source.Kind, request.Address ?? before?.Address.AbsoluteUri ?? "", request.UserName ?? source.UserName, request.Password ?? before?.Password);
        await CheckAsync(scope, source.Kind, access, cancellationToken);
        await store.ChangeAsync(source.Account, StateTypes.Calendar, null, _ => sources.SetAccessAsync(
            source.Account, id, access.Address.IdnHost, access.UserName, protector.Protect(access), clock.GetUtcNow(), cancellationToken), cancellationToken);
        await ListAgainAsync(source.Account, cancellationToken);
        return await DescribeAsync(scope, id, cancellationToken);
    }

    public async Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var source = await FindAsync(scope, id, cancellationToken);
        await store.ChangeAsync(source.Account, StateTypes.Calendar, null, _ => sources.DeleteAsync(source.Account, id, cancellationToken), cancellationToken);
        await ListAgainAsync(source.Account, cancellationToken);
    }

    private static CalendarSourceAccess ReadAccess(CalendarSourceKind kind, string address, string? userName, string? password, string language = "en")
    {
        if (kind is CalendarSourceKind.Holidays or CalendarSourceKind.Birthdays)
        {
            return kind == CalendarSourceKind.Birthdays ? CalendarSourceAccess.Own("birthdays", language)
                : HolidayRegions.Find(address) is { } region ? CalendarSourceAccess.Own(region.Id, language)
                : throw GroupwareRefusedException.Invalid("/address", "The holidays of this region are not known.");
        }

        var read = CalendarSourceAddress.Read(address, kind) ?? throw GroupwareRefusedException.Invalid("/address", "An https address without a user name is needed.");
        if (kind == CalendarSourceKind.Web)
        {
            return new(read, null, null);
        }

        // A colon would end the name on its way to the server.
        return userName?.Trim() is not { Length: > 0 } name || name.Contains(':', StringComparison.Ordinal) ? throw GroupwareRefusedException.Invalid("/userName", "A user name is needed.")
            : string.IsNullOrEmpty(password) ? throw GroupwareRefusedException.Invalid("/password", "A password is needed.")
            : new(read, name, password);
    }

    /// <returns>What the calendar calls itself.</returns>
    private async Task<string?> CheckAsync(PrincipalScope scope, CalendarSourceKind kind, CalendarSourceAccess access, CancellationToken cancellationToken)
    {
        if (access.Address.Host.Length != 0 && await guard.IsDeniedAsync(access.Address, cancellationToken))
        {
            throw new GroupwareRefusedException(ProblemCodes.PolicyViolation, "This is the own server.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestCheck);
        try
        {
            using var opened = await opener.OpenAsync(scope, kind, access, limit.Token);
            var calendars = await opened.Provider.ListCalendarsAsync(limit.Token);
            return calendars.Count == 0 ? throw new GroupwareRefusedException(ProblemCodes.NoCalendar) : kind == CalendarSourceKind.Web ? ToName(calendars[0].Name) : null;
        }
        catch (ProviderException exception) when (exception.Kind != ProviderErrorKind.Bug)
        {
            throw new GroupwareRefusedException(CalendarSourceProblems.CodeOf(exception.Kind), exception.Diagnostic);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GroupwareRefusedException(ProblemCodes.ProviderUnreachable);
        }
    }

    /// <summary>A name from the web can be anything.</summary>
    private static string? ToName(string text)
    {
        var name = string.Concat(text.Where(character => !char.IsControl(character))).Trim();
        return name.Length == 0 ? null : name.Length > 100 ? name[..100] : name;
    }

    /// <summary>
    /// Puts the calendars into the list now and their content soon after. If the own server does not answer at the moment, both come
    /// with the next synchronisation.
    /// </summary>
    private async Task ListAgainAsync(AccountScope account, CancellationToken cancellationToken)
    {
        try
        {
            await engine.RunAsync(account, async (providers, services) =>
            {
                var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None);
                await new GroupwareReader(account, scopes, objects, contacts, clock).ListCalendarsAsync(providers.Calendars, info, CancellationToken.None);
                return true;
            }, cancellationToken);
        }
        catch (ProviderException exception)
        {
            LogLater(account.AccountId.Value, exception.Message);
        }

        _ = SynchronizeAsync(account);
    }

    private async Task SynchronizeAsync(AccountScope account)
    {
        try
        {
            await engine.SynchronizeAsync(account, CancellationToken.None);
        }
        catch (Exception exception) when (exception is ProviderException or DbException or OperationCanceledException or ObjectDisposedException)
        {
            // The account notes it, and the usual synchronisation goes on.
            LogLater(account.AccountId.Value, exception.Message);
        }
    }

    private async Task<CalendarSourceSummary> DescribeAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) => (await FindAsync(scope, id, cancellationToken)).ToSummary();

    private async Task<CalendarSourceDto> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await sources.ListAsync(scope, cancellationToken)).FirstOrDefault(source => source.Id == id) ?? throw new ResourceNotFoundException("calendar source");

    [LoggerMessage(726, LogLevel.Information, "The new list of calendars of account {AccountId} comes later: {Reason}")]
    private partial void LogLater(Guid accountId, string reason);
}
