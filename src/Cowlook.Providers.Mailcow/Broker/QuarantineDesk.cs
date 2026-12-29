using Cowlook.Core.Broker;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// What mailcow has held back for one mailbox (architecture/02, section 5.5). mailcow answers with the messages of everybody and checks
/// nothing for a key, so every step here looks first whose message it is.
/// </summary>
internal sealed class QuarantineDesk(IMailcowApi api, TimeProvider clock) : IDisposable
{
    /// <summary>One answer serves everybody who asks at about the same time.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _turn = new(1);

    /// <summary>A message is held in memory as a whole. The broker has to go on whatever somebody opens.</summary>
    private readonly SemaphoreSlim _readings = new(2);
    private (DateTimeOffset At, IReadOnlyList<MailcowQuarantineItem> Items)? _known;

    public void Dispose()
    {
        _turn.Dispose();
        _readings.Dispose();
    }

    public async Task<IReadOnlyList<QuarantinedMessage>> ListAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. (await ListAllAsync(cancellationToken)).Where(item => IsFor(item, mailbox)).Select(item => item.Message).OrderByDescending(message => message.HeldAt)];

    /// <returns>Null if there is no such message for this mailbox.</returns>
    public async Task<QuarantinedContent?> ReadAsync(string mailbox, int id, CancellationToken cancellationToken)
    {
        if (await FindAsync(mailbox, id, cancellationToken) is not { } item)
        {
            return null;
        }

        await _readings.WaitAsync(cancellationToken);
        try
        {
            return new(item.Message, await api.ReadQuarantinedAsync(id, cancellationToken));
        }
        finally
        {
            _readings.Release();
        }
    }

    /// <summary>mailcow delivers it, and its spam filter learns that it was none.</summary>
    /// <returns>False if there is no such message for this mailbox, or if it carries a virus.</returns>
    public async Task<bool> ReleaseAsync(string mailbox, int id, CancellationToken cancellationToken)
    {
        if (await FindAsync(mailbox, id, cancellationToken) is not { Message.HasVirus: false })
        {
            return false;
        }

        await ChangeAsync(() => api.ReleaseQuarantinedAsync(id, cancellationToken));
        return true;
    }

    /// <returns>False if there is no such message for this mailbox.</returns>
    public async Task<bool> DeleteAsync(string mailbox, int id, CancellationToken cancellationToken)
    {
        if (await FindAsync(mailbox, id, cancellationToken) is null)
        {
            return false;
        }

        await ChangeAsync(() => api.DeleteQuarantinedAsync(id, cancellationToken));
        return true;
    }

    /// <summary>What was known is out of date afterwards, also if the answer did not arrive.</summary>
    private async Task ChangeAsync(Func<Task> change)
    {
        try
        {
            await change();
        }
        finally
        {
            _known = null;
        }
    }

    private static bool IsFor(MailcowQuarantineItem item, string mailbox) => item.Mailbox.Equals(mailbox, StringComparison.OrdinalIgnoreCase);

    private async Task<MailcowQuarantineItem?> FindAsync(string mailbox, int id, CancellationToken cancellationToken) =>
        (await ListAllAsync(cancellationToken)).FirstOrDefault(item => item.Message.Id == id && IsFor(item, mailbox));

    private async Task<IReadOnlyList<MailcowQuarantineItem>> ListAllAsync(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            if (_known is { } known && clock.GetUtcNow() - known.At < Lifetime)
            {
                return known.Items;
            }

            var items = await api.ListQuarantineAsync(cancellationToken);
            _known = (clock.GetUtcNow(), items);
            return items;
        }
        finally
        {
            _turn.Release();
        }
    }
}
