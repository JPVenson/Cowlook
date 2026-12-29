using System.IO.Compression;

namespace Cowlook.Server.Services.Mail;

/// <summary>The messages in a file somebody imports. Its kind is seen from its first bytes, whatever its name says.</summary>
internal sealed class MessageArchive : IAsyncDisposable
{
    private const int LongestHeaderName = 80;
    private static readonly byte[] _separator = "From "u8.ToArray();
    private readonly Stream _file;
    private readonly ZipArchive? _zip;
    private readonly IReadOnlyList<ZipArchiveEntry> _entries = [];
    private readonly IReadOnlyList<(long Start, long End)> _pieces = [];

    private MessageArchive(Stream file, ZipArchive? zip, IReadOnlyList<(long, long)> pieces)
    {
        (_file, _zip, _pieces) = (file, zip, pieces);
        _entries = zip is null ? [] : [.. zip.Entries.Where(entry => entry.Length > 0 && entry.FullName.EndsWith(".eml", StringComparison.OrdinalIgnoreCase)).OrderBy(entry => entry.FullName, StringComparer.Ordinal)];
    }

    /// <summary>0 if this is something else.</summary>
    public int Count => _zip is null ? _pieces.Count : _entries.Count;

    /// <param name="file">Can be read from any place.</param>
    public static async Task<MessageArchive> OpenAsync(Stream file, CancellationToken cancellationToken)
    {
        file.Position = 0;
        var start = new byte[LongestHeaderName + 1];
        var length = await file.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        file.Position = 0;
        if (start.AsSpan().StartsWith("PK\u0003\u0004"u8))
        {
            try
            {
                return new(file, await ZipArchive.CreateAsync(file, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken), []);
            }
            catch (InvalidDataException)
            {
                return new(file, null, []);
            }
        }

        return new(file, null, start.AsSpan().StartsWith(_separator) ? await SplitAsync(file, cancellationToken) : BeginsWithHeader(start.AsSpan(0, length)) ? [(0, file.Length)] : []);
    }

    /// <summary>Copies a message.</summary>
    /// <returns>False if it is larger than allowed or damaged. What an archive says about the size of its content is not trusted.</returns>
    public async Task<bool> CopyAsync(int index, Stream target, long maxBytes, CancellationToken cancellationToken)
    {
        if (_zip is null)
        {
            var (start, end) = _pieces[index];
            _file.Position = start;
            return end - start <= maxBytes && await CopyAsync(_file, target, end - start, cancellationToken) == end - start;
        }

        try
        {
            await using var content = await _entries[index].OpenAsync(cancellationToken);
            return await CopyAsync(content, target, maxBytes + 1, cancellationToken) <= maxBytes;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public ValueTask DisposeAsync() => _zip?.DisposeAsync() ?? ValueTask.CompletedTask;

    private static async Task<long> CopyAsync(Stream source, Stream target, long most, CancellationToken cancellationToken)
    {
        var (buffer, copied) = (new byte[81_920], 0L);
        while (copied < most && await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, most - copied)), cancellationToken) is > 0 and var length)
        {
            await target.WriteAsync(buffer.AsMemory(0, length), cancellationToken);
            copied += length;
        }

        return copied;
    }

    /// <summary>A message begins with the name of a header field and a colon.</summary>
    private static bool BeginsWithHeader(ReadOnlySpan<byte> start) =>
        start.IndexOf((byte)':') is > 0 and var colon && start[..colon].IndexOfAnyExceptInRange((byte)'!', (byte)'~') < 0;

    /// <summary>
    /// The places of the messages in a file of the mbox format (RFC 4155): each one stands behind a line that begins with "From ", names a time
    /// and follows an empty line. Not every program marks a sentence that begins with this word.
    /// </summary>
    private static async Task<IReadOnlyList<(long, long)>> SplitAsync(Stream file, CancellationToken cancellationToken)
    {
        var (buffer, position, column, lineStart, isAfterEmpty, isSeparator) = (new byte[81_920], 0L, 0, 0L, true, false);
        var (pieces, begin) = (new List<(long, long)>(), -1L);
        var (matches, hasTime) = (true, false);
        while (await file.ReadAsync(buffer, cancellationToken) is > 0 and var length)
        {
            foreach (var value in buffer.AsSpan(0, length))
            {
                position++;
                if (value != '\n')
                {
                    matches = matches && (column >= _separator.Length || value == _separator[column]);
                    isSeparator |= isAfterEmpty && matches && column == _separator.Length - 1;
                    hasTime |= value == ':';
                    column += value == '\r' ? 0 : 1;
                    continue;
                }

                if (isSeparator && hasTime)
                {
                    if (begin >= 0)
                    {
                        pieces.Add((begin, lineStart));
                    }

                    begin = position;
                }

                (isAfterEmpty, isSeparator, matches, hasTime, column, lineStart) = (column == 0, false, true, false, 0, position);
            }
        }

        if (begin >= 0 && begin < position)
        {
            pieces.Add((begin, position));
        }

        return pieces;
    }
}
