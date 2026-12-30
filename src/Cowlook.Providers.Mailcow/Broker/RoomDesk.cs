using Cowlook.Contracts;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>What people can book in the domain of their mailbox (architecture/02, section 5.8). SOGo shows them the same entries, but does not say which of them are rooms.</summary>
internal sealed class RoomDesk(IMailcowApi api, TimeProvider clock) : IDisposable
{
    /// <summary>Hardly anybody builds a room in the meantime.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _turn = new(1);
    private (IReadOnlyList<MailcowResource> Items, DateTimeOffset ReadAt)? _known;

    public void Dispose() => _turn.Dispose();

    public async Task<IReadOnlyList<BookableRoom>> ListAsync(string mailbox, CancellationToken cancellationToken)
    {
        var domain = mailbox[(mailbox.LastIndexOf('@') + 1)..];
        return [.. (await ListAllAsync(cancellationToken)).Where(item => item.Domain.Equals(domain, StringComparison.OrdinalIgnoreCase))
            .Select(item => new BookableRoom(item.Address, item.Name, item.Kind == "location" ? "room" : "resource")).OrderBy(room => room.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<IReadOnlyList<MailcowResource>> ListAllAsync(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            if (_known is not { } known || clock.GetUtcNow() - known.ReadAt >= Lifetime)
            {
                _known = known = (await api.ListResourcesAsync(cancellationToken), clock.GetUtcNow());
            }

            return known.Items;
        }
        finally
        {
            _turn.Release();
        }
    }
}
