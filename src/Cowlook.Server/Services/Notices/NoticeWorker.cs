using System.Data.Common;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Notices;

/// <summary>
/// Tells people about new mail and due reminders while no tab is open. It cares only for those who have asked for it in one of their
/// browsers, and keeps their mailboxes connected.
/// </summary>
internal sealed partial class NoticeWorker(
    IServiceScopeFactory scopes, ChangeHub hub, IMailboxEngine mail, IGroupwareEngine groupware, NotificationOptions options, TimeProvider clock, ILogger<NoticeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(30);

    /// <summary>Calendars of people who are not here change seldom, and no server reports it.</summary>
    private static readonly TimeSpan VisitInterval = TimeSpan.FromMinutes(15);

    /// <summary>After a restart: what became due shortly before is told once more rather than never.</summary>
    private static readonly TimeSpan LookBack = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan KeepMail = TimeSpan.FromHours(12);
    private static readonly TimeSpan KeepReminder = TimeSpan.FromHours(1);

    /// <summary>More messages than this at once are one notice.</summary>
    private const int MostNotices = 3;

    private DateTimeOffset _toldUntil;
    private DateTimeOffset _nextVisit;

    /// <summary>One round: whom to care for, and which reminders have become due since the last one.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var since = _toldUntil == default ? now - LookBack : _toldUntil;
        _toldUntil = now;
        IReadOnlyList<(PrincipalId Principal, string Zone)> people;
        await using (var services = scopes.CreateAsyncScope())
        {
            people = await services.ServiceProvider.GetRequiredService<IPushTargetRepository>().ListPeopleAsync(cancellationToken);
        }

        mail.SetAwaited(people.Select(person => person.Principal).ToHashSet());
        var visits = now >= _nextVisit;
        _nextVisit = visits ? now + VisitInterval : _nextVisit;
        foreach (var (principal, zone) in people)
        {
            if (visits)
            {
                groupware.Visit(new(principal));
            }

            await WithPersonAsync(principal, (scope, services, general) => general.ReminderWindow
                ? TellRemindersAsync(scope, services, general, zone, since, now, cancellationToken) : Task.CompletedTask, cancellationToken);
        }
    }

    /// <summary>Tells one person about messages that have just come into the inbox.</summary>
    public Task TellMailAsync(PrincipalId principal, IReadOnlyList<Guid> ids, CancellationToken cancellationToken) =>
        WithPersonAsync(principal, async (scope, services, general) =>
        {
            if (!general.MailNotices || await services.GetRequiredService<IPushTargetRepository>().ListAsync(scope, cancellationToken) is not { Count: > 0 } browsers)
            {
                return;
            }

            var messages = await services.GetRequiredService<IMessageRepository>().ListAsync(scope, [.. ids.Select(id => new MessageId(id))], cancellationToken);
            var inboxes = (await services.GetRequiredService<IFolderService>().ListAsync(scope, [], cancellationToken)).Where(folder => folder.Role == FolderRoles.Inbox).ToDictionary(folder => folder.Id);
            var arrived = messages.Where(message => !message.IsSeen && inboxes.ContainsKey(message.FolderId.Value)).OrderBy(message => message.ReceivedAt).ToList();
            var unread = inboxes.Values.Sum(folder => folder.Unread);
            var sender = services.GetRequiredService<NoticeSender>();
            foreach (var group in browsers.GroupBy(browser => browser.Language))
            {
                var text = new NoticeText(group.Key, general.TimeFormat);
                if (arrived.Count > MostNotices)
                {
                    await sender.SendAsync(scope, group, _ => new("mail", "several", text.Several(arrived.Count), "", "/mail", unread), KeepMail, cancellationToken);
                    continue;
                }

                foreach (var message in arrived)
                {
                    var id = message.Id.Value.ToString();
                    await sender.SendAsync(scope, group, hasDetails => hasDetails
                        ? new("mail", id, message.From?.Name ?? message.From?.Address ?? text.NewMail, string.IsNullOrWhiteSpace(message.Subject) ? text.NoSubject : message.Subject, $"/mail?open={id}", unread)
                        : new("mail", id, text.NewMail, "", $"/mail?open={id}", unread), KeepMail, cancellationToken);
                }
            }
        }, cancellationToken);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        options.IsPushEnabled ? Task.WhenAll(FollowTimeAsync(stoppingToken), FollowMailAsync(stoppingToken)) : Task.CompletedTask;

    private static async Task TellRemindersAsync(PrincipalScope scope, IServiceProvider services, Contracts.GeneralSettings general, string zone, DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var due = (await services.GetRequiredService<IReminderService>().ListAsync(scope, zone, TimeSpan.Zero, cancellationToken)).Items
            .Where(reminder => reminder.DueAt > since && reminder.DueAt <= now).ToList();
        if (due.Count == 0)
        {
            return;
        }

        var browsers = await services.GetRequiredService<IPushTargetRepository>().ListAsync(scope, cancellationToken);
        foreach (var group in browsers.GroupBy(browser => browser.Language))
        {
            var text = new NoticeText(group.Key, general.TimeFormat);
            foreach (var reminder in due)
            {
                var url = reminder.Kind == "task" ? "/tasks" : "/calendar";
                await services.GetRequiredService<NoticeSender>().SendAsync(scope, group, hasDetails => hasDetails
                    ? new("reminder", reminder.Id, string.IsNullOrWhiteSpace(reminder.Title) ? text.NoTitle : reminder.Title, text.Describe(reminder), url)
                    : new("reminder", reminder.Id, text.Reminder, "", url), KeepReminder, cancellationToken);
            }
        }
    }

    private async Task WithPersonAsync(PrincipalId principal, Func<PrincipalScope, IServiceProvider, Contracts.GeneralSettings, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            var scope = new PrincipalScope(principal);
            await using var services = scopes.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
            await work(scope, services.ServiceProvider, (await services.ServiceProvider.GetRequiredService<ISettingsService>().GetAsync(scope, cancellationToken)).Values.General);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
        {
            // One person must not keep the others from hearing of anything.
            LogFailure(exception.GetType().Name);
        }
    }

    private async Task FollowTimeAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Round, clock);
        do
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (DbException exception)
            {
                LogFailure(exception.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task FollowMailAsync(CancellationToken stoppingToken)
    {
        await foreach (var (principal, messages) in hub.NewMail.ReadAllAsync(stoppingToken))
        {
            await TellMailAsync(principal, messages, stoppingToken);
        }
    }

    [LoggerMessage(981, LogLevel.Warning, "Somebody could not be told about news: {Reason}")]
    private partial void LogFailure(string reason);
}
