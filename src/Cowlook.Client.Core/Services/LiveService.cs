using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <remarks>
/// The first event of every connection is the whole state vector, so a connection that broke needs no replay: whatever
/// differs is read again (architecture/05, section 6.4).
/// </remarks>
public sealed class LiveService(
    IEventRepository events, IMailService mail, IReadingService reading, ISettingsService settings, IComposeService compose,
    IOutboxService outbox, ISenderService senders, IFilterService filters, ICategoryService categories, IAccountService accounts, ClientSession session, TimeProvider clock) : ILiveService
{
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);

    private StateVector? _known;

    public event Action<IReadOnlyList<Guid>>? NewMail;
    public event Action? ConnectionChanged;
    public event Action<ChangeEvent>? ChangeReceived;

    public bool IsConnected { get; private set; } = true;

    public async Task RunAsync()
    {
        var pause = TimeSpan.FromSeconds(1);
        while (!session.Lifetime.IsCancellationRequested)
        {
            try
            {
                await ListenAsync();
                pause = TimeSpan.FromSeconds(1);
            }
            catch (Exception exception) when (RequestFailure.Matches(exception) || exception is IOException)
            {
                session.EndIfRefused(exception);
                SetConnected(exception is ApiException { Problem: not null });
                await PollAsync();
            }

            await Task.Delay(pause, clock, session.Lifetime).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            pause = TimeSpan.FromTicks(Math.Min(LongestPause.Ticks, pause.Ticks * 2));
        }
    }

    private async Task ListenAsync()
    {
        // The server gives a sign of life every 20 seconds. Without one the connection is dead, even if nothing says so.
        using var alive = CancellationTokenSource.CreateLinkedTokenSource(session.Lifetime);
        alive.CancelAfter(Silence);
        await foreach (var item in events.ListenAsync(alive.Token))
        {
            alive.CancelAfter(Silence);
            SetConnected(true);
            if (item.HasEnded)
            {
                session.End();
                return;
            }

            if (item.States is { } states)
            {
                await CompareAsync(states);
            }
            else if (item.Change is { } change)
            {
                await FollowAsync(change);
            }
        }
    }

    /// <summary>Where a proxy does not let the stream through, the tab asks instead (D-80).</summary>
    private async Task PollAsync()
    {
        try
        {
            await CompareAsync(await events.GetStatesAsync(session.Lifetime));
            SetConnected(true);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
        }
    }

    private async Task CompareAsync(StateVector states)
    {
        var known = _known;
        _known = states;
        if (known is null)
        {
            // What the start has read may be a moment older than this.
            await mail.RefreshFoldersAsync();
            return;
        }

        foreach (var (type, state) in states.Principal.Where(entry => known.Principal.GetValueOrDefault(entry.Key) != entry.Value))
        {
            await FollowAsync(new(null, type, state));
        }

        foreach (var (account, types) in states.Accounts)
        {
            foreach (var (type, state) in types.Where(entry => known.Accounts.GetValueOrDefault(account)?.GetValueOrDefault(entry.Key) != entry.Value))
            {
                await FollowAsync(new(account, type, state));
            }
        }
    }

    private async Task FollowAsync(ChangeEvent change)
    {
        ChangeReceived?.Invoke(change);
        switch (change.Type)
        {
            case StateTypes.Folder:
                await mail.RefreshFoldersAsync();
                break;
            case StateTypes.Message:
                mail.NoteMessagesChanged(change.ContainerIds);
                await reading.RefreshAsync();
                if (change.NewMailIds is { Count: > 0 } arrived)
                {
                    NewMail?.Invoke(arrived);
                }

                break;
            case StateTypes.Draft:
                await compose.RefreshAsync();
                break;
            case StateTypes.Outbox:
                await outbox.LoadAsync();
                break;
            case StateTypes.Identity:
                await senders.ReloadAsync();
                break;
            case StateTypes.Category:
                await categories.LoadAsync();
                break;
            case StateTypes.Rules or StateTypes.MailboxSettings:
                await filters.NoteChangedAsync(change.Type);
                break;
            case StateTypes.Settings:
                await settings.ReloadAsync();
                break;
            case StateTypes.Account:
                // One has come or gone, or its mail server has refused the password.
                await accounts.ReloadAsync();
                await mail.RefreshFoldersAsync();
                await senders.ReloadAsync();
                await compose.RefreshAsync();
                break;
        }
    }

    private async Task RecoverAsync()
    {
        await mail.RecoverAsync();
        await reading.RecoverAsync();
    }

    private void SetConnected(bool isConnected)
    {
        if (IsConnected != isConnected)
        {
            IsConnected = isConnected;
            ConnectionChanged?.Invoke();
            if (isConnected)
            {
                _ = RecoverAsync();
            }
        }
    }
}
