using MimeKit;

namespace Cowlook.Rendering.Compose;

/// <summary>The opened attachments of one message, sorted by what the HTML shows. Disposing closes their files.</summary>
internal sealed class ComposedParts : IAsyncDisposable
{
    private readonly List<Stream> _streams = [];

    public List<MimeEntity> Inline { get; } = [];

    public List<MimeEntity> Attached { get; } = [];

    public void Track(Stream stream) => _streams.Add(stream);

    public async ValueTask DisposeAsync()
    {
        foreach (var stream in _streams)
        {
            await stream.DisposeAsync();
        }
    }
}
