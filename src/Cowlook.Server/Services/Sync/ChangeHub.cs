using System.Collections.Concurrent;
using System.Threading.Channels;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Sync;

/// <summary>
/// Hands changes to the open event streams. It keeps nothing: whoever was not connected compares the state vector afterwards.
/// </summary>
internal sealed class ChangeHub
{
    private const int Capacity = 256;

    private readonly ConcurrentDictionary<PrincipalId, ConcurrentDictionary<Guid, Channel<ChangeNotice>>> _streams = new();

    public ChannelReader<ChangeNotice> Subscribe(PrincipalId principal, CancellationToken untilCancelled)
    {
        // A stream that falls far behind is closed by its reader. The client connects again and compares.
        var channel = Channel.CreateBounded<ChangeNotice>(new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        var id = Guid.NewGuid();
        var streams = _streams.GetOrAdd(principal, _ => new());
        streams[id] = channel;
        untilCancelled.Register(() => streams.TryRemove(id, out _));
        return channel.Reader;
    }

    public int CountStreams() => _streams.Values.Sum(streams => streams.Count);

    public void Publish(PrincipalId principal, ChangeNotice notice)
    {
        if (_streams.TryGetValue(principal, out var streams))
        {
            foreach (var channel in streams.Values)
            {
                channel.Writer.TryWrite(notice);
            }
        }
    }
}
