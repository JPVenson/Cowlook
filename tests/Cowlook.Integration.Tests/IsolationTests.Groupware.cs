using System.Text.Json;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Services.Groupware;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

public sealed partial class IsolationTests
{
    private const string VictimUid = "private-event";

    private sealed record GroupwareVictim(CalendarId Calendar, CalendarItemId Event, CalendarItemId Task, AddressBookId Book, ContactId Contact, Guid Source)
    {
        public IEnumerable<Guid> Ids => [Calendar.Value, Event.Value, Task.Value, Book.Value, Contact.Value, Source];
    }

    private static readonly CalendarPreferenceDto StolenPreference = new("#666666", "stolen", IsVisible: false, 666, RemindersEnabled: false, IsDefault: false, IsDefaultTaskList: false);
    private static readonly DateTimeOffset Always = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Never = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private Dictionary<string, Func<IServiceProvider, PrincipalScope, Victim, Task<object?>>> GroupwareAttacks => new()
    {
        ["IGroupwareAccountRepository.FindAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Null(await services.GetRequiredService<IGroupwareAccountRepository>().FindAsync(new(scope.PrincipalId, victim.Account), _token));
            return null;
        },
        ["IGroupwareAccountRepository.PutAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => services.GetRequiredService<IGroupwareAccountRepository>()
            .PutAsync(new(scope.PrincipalId, victim.Account), new(["stolen@example.org"], null, SchedulingMode.None, SchedulingMode.None, false), _token)),
        ["ICalendarRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await Calendars(services).ListAsync(scope, _token),
        ["ICalendarRepository.ReplaceAllAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Calendars(services).ReplaceAllAsync(
            new(scope.PrincipalId, victim.Account), [], new Dictionary<string, CalendarId>(), new Dictionary<string, CalendarPreferenceDto>(), Now, _token)),
        ["ICalendarRepository.SetPreferenceAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Calendars(services).SetPreferenceAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, StolenPreference, _token)),
        ["ICalendarRepository.SetCheckpointAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Calendars(services).SetCheckpointAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, new("stolen", 1, "stolen"), Now, _token)),
        ["ICalendarPublicationRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await services.GetRequiredService<ICalendarPublicationRepository>().ListAsync(scope, _token),
        ["ICalendarPublicationRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => services.GetRequiredService<ICalendarPublicationRepository>()
            .DeleteAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, _token)),
        ["ICalendarPublicationRepository.NoteReadAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => services.GetRequiredService<ICalendarPublicationRepository>()
            .NoteReadAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, Now, _token)),
        ["ICalendarSourceRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await Sources(services).ListAsync(scope, _token),
        ["ICalendarSourceRepository.SetAccessAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Sources(services).SetAccessAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Source, "stolen.example", "stolen", [6, 6, 6], Now, _token)),
        ["ICalendarSourceRepository.SetStateAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Sources(services).SetStateAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Source, [1, 2, 3], new(Now, Now, Never, 6, "stolen"), _token)),
        ["ICalendarSourceRepository.MakeDueAsync(PrincipalScope)"] = (services, scope, _) => CommitAsync(services, () => Sources(services).MakeDueAsync(scope, Never, Now, _token)),
        ["ICalendarSourceRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Sources(services).DeleteAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Source, _token)),
        ["ICalendarItemRepository.FindAsync(PrincipalScope)"] = async (services, scope, victim) => await Items(services).FindAsync(scope, victim.Groupware.Event, _token),
        ["ICalendarItemRepository.FindByUidAsync(AccountScope)"] = async (services, scope, victim) =>
            await Items(services).FindByUidAsync(new(scope.PrincipalId, victim.Account), VictimUid, _token),
        ["ICalendarItemRepository.ListOccurrencesAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await Items(services).ListOccurrencesAsync(scope, [victim.Groupware.Calendar], Always, Never, Always, Never, 100, _token),
        ["ICalendarItemRepository.SearchAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await Items(services).SearchAsync(scope, [victim.Groupware.Calendar], [], Always, Always, 100, _token),
        ["ICalendarItemRepository.ListWithReminderAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await Items(services).ListWithReminderAsync(scope, [victim.Groupware.Calendar], Always, Never, _token),
        ["ICalendarItemRepository.ListSeriesAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await Items(services).ListSeriesAsync(scope, [victim.Groupware.Calendar], Always, Never, _token),
        ["ICalendarItemRepository.ListTasksAsync(PrincipalScope)"] = async (services, scope, victim) => await Items(services).ListTasksAsync(scope, [victim.Groupware.Calendar], _token),
        ["ICalendarItemRepository.ListTextsAsync(AccountScope)"] = async (services, scope, victim) =>
            await Items(services).ListTextsAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, null, 100, _token),
        ["ICalendarItemRepository.ListVersionsAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Empty(await Items(services).ListVersionsAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, _token));
            return null;
        },
        ["ICalendarItemRepository.ListOutdatedAsync(AccountScope)"] = async (services, scope, victim) =>
            await Items(services).ListOutdatedAsync(new(scope.PrincipalId, victim.Account), "stolen", Never, 100, _token),
        ["ICalendarItemRepository.ApplyAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Items(services).ApplyAsync(new(scope.PrincipalId, victim.Account),
            victim.Groupware.Calendar, [new(victim.Groupware.Event, "/stolen", null, "stolen", "stolen", false, ParseStatus.Ok, false, null, null, null, "", [], [])],
            [$"/{victim.User.Address}/private/event.ics"], 666, null, _token)),
        ["ICalendarItemRepository.RemoveAsync(AccountScope)"] = (services, scope, victim) => RunAsync(Items(services).RemoveAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Event, _token)),
        ["ICalendarItemRepository.ListSplitsAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Empty(await Items(services).ListSplitsAsync(new(scope.PrincipalId, victim.Account), _token));
            return null;
        },
        ["ICalendarItemRepository.NoteSplitAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(Items(services).NoteSplitAsync(new(scope.PrincipalId, victim.Account), new(victim.Groupware.Event, "stolen", Guid.NewGuid()), _token)),
        ["ICalendarItemRepository.ForgetSplitAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(Items(services).ForgetSplitAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Event, _token)),
        ["ICalendarItemRepository.SetTaskPreferenceAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Items(services).SetTaskPreferenceAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Calendar, "private-task", new DateOnly(2000, 1, 1), 666, Now, _token)),
        ["ICalendarItemRepository.SetTaskOrderAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Items(services).SetTaskOrderAsync(
            new(scope.PrincipalId, victim.Account), [new(victim.Groupware.Calendar, "private-task", 666)], Now, _token)),
        ["ICalendarItemRepository.FindReplyTimeAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Null(await Items(services).FindReplyTimeAsync(new(scope.PrincipalId, victim.Account), VictimUid, "", "ben@example.org", _token));
            return null;
        },
        ["ICalendarItemRepository.SetReplyTimeAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Items(services).SetReplyTimeAsync(
            new(scope.PrincipalId, victim.Account), VictimUid, "", "ben@example.org", Never, _token)),
        ["IReminderStateRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await services.GetRequiredService<IReminderStateRepository>().ListAsync(scope, _token),
        ["IReminderStateRepository.PutAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => services.GetRequiredService<IReminderStateRepository>().PutAsync(
            new(scope.PrincipalId, victim.Account), new(victim.Account, victim.Groupware.Calendar, VictimUid, "", "alarm", null, Never), Now, _token)),
        ["IReminderStateRepository.DeleteExpiredAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<IReminderStateRepository>().DeleteExpiredAsync(new(scope.PrincipalId, victim.Account), Never.AddYears(1), _token)),
        ["IContactRepository.ListBooksAsync(PrincipalScope)"] = async (services, scope, _) => await Contacts(services).ListBooksAsync(scope, _token),
        ["IContactRepository.ReplaceBooksAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Contacts(services).ReplaceBooksAsync(
            new(scope.PrincipalId, victim.Account), [], new Dictionary<string, AddressBookId>(), Now, _token)),
        ["IContactRepository.SetDefaultBookAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Contacts(services).SetDefaultBookAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Book, _token)),
        ["IContactRepository.SetCheckpointAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Contacts(services).SetCheckpointAsync(
            new(scope.PrincipalId, victim.Account), victim.Groupware.Book, new("stolen", 1, "stolen"), Now, _token)),
        ["IContactRepository.ListPhotosAsync(PrincipalScope)"] = async (services, scope, _) => await Contacts(services).ListPhotosAsync(scope, 100, _token),
        ["IContactRepository.ListAsync(PrincipalScope)"] = async (services, scope, victim) => await Contacts(services).ListAsync(scope, [victim.Groupware.Book], [], null, 0, 100, _token),
        ["IContactRepository.CountByInitialAsync(PrincipalScope)"] = async (services, scope, victim) =>
        {
            Assert.Empty(await Contacts(services).CountByInitialAsync(scope, [victim.Groupware.Book], [], null, _token));
            return null;
        },
        ["IContactRepository.ListBirthdayTextsAsync(PrincipalScope)"] = async (services, scope, _) =>
        {
            Assert.DoesNotContain(await services.GetRequiredService<IContactRepository>().ListBirthdayTextsAsync(scope, _token), text => text.Contains("Private", StringComparison.Ordinal));
            return null;
        },
        ["IContactRepository.FindAsync(PrincipalScope)"] = async (services, scope, victim) => await Contacts(services).FindAsync(scope, victim.Groupware.Contact, _token),
        ["IContactRepository.FindMembersAsync(AccountScope)"] = async (services, scope, victim) =>
            await Contacts(services).FindMembersAsync(new(scope.PrincipalId, victim.Account), ["contact.vcf", "private-contact"], _token),
        ["IContactRepository.ListTextsAsync(AccountScope)"] = async (services, scope, victim) =>
            await Contacts(services).ListTextsAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Book, null, 100, _token),
        ["IContactRepository.FindUidsAsync(AccountScope)"] = async (services, scope, victim) =>
            await Contacts(services).FindUidsAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Book, [VictimUid], _token),
        ["IContactRepository.ListVersionsAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Empty(await Contacts(services).ListVersionsAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Book, _token));
            return null;
        },
        ["IContactRepository.ApplyAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Contacts(services).ApplyAsync(new(scope.PrincipalId, victim.Account),
            victim.Groupware.Book, [new(victim.Groupware.Contact, "/stolen", null, "stolen", null, null)], [$"/{victim.User.Address}/book/contact.vcf"], 666, null, _token)),
        ["IContactRepository.RemoveAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(Contacts(services).RemoveAsync(new(scope.PrincipalId, victim.Account), victim.Groupware.Contact, _token))
    };

    private static ICalendarRepository Calendars(IServiceProvider services) => services.GetRequiredService<ICalendarRepository>();

    private static ICalendarSourceRepository Sources(IServiceProvider services) => services.GetRequiredService<ICalendarSourceRepository>();

    private static ICalendarItemRepository Items(IServiceProvider services) => services.GetRequiredService<ICalendarItemRepository>();

    private static IContactRepository Contacts(IServiceProvider services) => services.GetRequiredService<IContactRepository>();

    /// <summary>One row in every table of calendars and contacts. No synchronisation changes anything afterwards.</summary>
    private async Task<GroupwareVictim> FillCalendarsAsync(TestUser user)
    {
        await CalendarSamples.FillAsync(user.Address, VictimUid, "private-task", "private-contact");
        await user.SynchronizeCalendarsAsync(server);
        return await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            var calendar = Assert.Single(await Calendars(services).ListAsync(user.Scope, _token), calendar => calendar.Listed.RemoteKey.EndsWith("/private/", StringComparison.Ordinal));
            var items = await database.CalendarObjects.AsNoTracking().ToListAsync(_token);
            var contact = Assert.Single(await database.Contacts.AsNoTracking().ToListAsync(_token));
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            await Items(services).SetTaskPreferenceAsync(user.Account, calendar.Id, "private-task", new DateOnly(2026, 12, 28), 1, Now, _token);
            await Items(services).SetReplyTimeAsync(user.Account, VictimUid, "", "ben@example.org", Now, _token);
            await services.GetRequiredService<IReminderStateRepository>().PutAsync(user.Account, new(user.Account.AccountId, calendar.Id, VictimUid, "", "alarm", Now, Never), Now, _token);
            var source = new CalendarSourceDto(Guid.CreateVersion7(), user.Account, CalendarSourceKind.Web, "Private", "private.example", null, [1, 2, 3], new(null, null, Never));
            Sources(services).Add(source, Now);
            await services.GetRequiredService<ICalendarPublicationRepository>().PutAsync(new(user.Account, calendar.Id, Guid.NewGuid().ToByteArray(), [2], "busy", "en", Now, null), _token);
            await transaction.CommitAsync(_token);
            return new GroupwareVictim(calendar.Id, new(items.Single(item => !item.IsTask).Id), new(items.Single(item => item.IsTask).Id), new(contact.AddressBookId), new(contact.Id), source.Id);
        });
    }

    private async Task<string> SnapshotCalendarsAsync(CowlookDbContext database) => JsonSerializer.Serialize(new object[]
    {
        await database.GroupwareAccounts.AsNoTracking().ToListAsync(_token),
        await database.Calendars.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
        await database.CalendarSources.AsNoTracking().ToListAsync(_token),
        await database.CalendarPublications.AsNoTracking().ToListAsync(_token),
        await database.CalendarPreferences.AsNoTracking().OrderBy(row => row.CalendarId).ToListAsync(_token),
        await database.CalendarObjects.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
        await database.CalendarItems.AsNoTracking().OrderBy(row => row.ObjectId).ToListAsync(_token),
        await database.CalendarOccurrences.AsNoTracking().OrderBy(row => row.ObjectId).ThenBy(row => row.OccurrenceKey).ToListAsync(_token),
        await database.TaskPreferences.AsNoTracking().ToListAsync(_token),
        await database.AttendeeReplies.AsNoTracking().ToListAsync(_token),
        await database.ReminderStates.AsNoTracking().ToListAsync(_token),
        await database.AddressBooks.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
        await database.Contacts.AsNoTracking().ToListAsync(_token)
    });
}
