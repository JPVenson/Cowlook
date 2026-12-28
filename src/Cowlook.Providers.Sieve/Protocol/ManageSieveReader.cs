using System.Globalization;
using System.Text;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>Reads responses (RFC 5804, section 4) from a stream within fixed bounds.</summary>
internal sealed class ManageSieveReader(Stream stream, ManageSieveLimits limits)
{
    private readonly byte[] _buffer = new byte[8192];
    private int _position;
    private int _length;
    private int _lineBytes;
    private int _responseBytes;

    /// <summary>True when the server sent something nobody asked for. Before a TLS handshake that is an attack.</summary>
    public bool HasBufferedData => _position < _length;

    public async Task<ManageSieveResponse> ReadResponseAsync(CancellationToken cancellationToken)
    {
        var lines = new List<IReadOnlyList<ReadOnlyMemory<byte>>>();
        _responseBytes = 0;
        while (true)
        {
            _lineBytes = 0;
            var first = await PeekAsync(cancellationToken);
            if (first is (byte)'"' or (byte)'{')
            {
                lines.Add(await ReadDataLineAsync(cancellationToken));
                continue;
            }

            var word = await ReadAtomAsync(cancellationToken);
            var status = word.ToUpperInvariant() switch
            {
                "OK" => ResponseStatus.Ok,
                "NO" => ResponseStatus.No,
                "BYE" => ResponseStatus.Bye,
                _ => throw Malformed("a line starts with an unknown word")
            };
            var (code, text) = await ReadStatusRestAsync(cancellationToken);
            return new ManageSieveResponse(lines, status, code, text);
        }
    }

    private async Task<List<ReadOnlyMemory<byte>>> ReadDataLineAsync(CancellationToken cancellationToken)
    {
        var values = new List<ReadOnlyMemory<byte>>();
        while (true)
        {
            values.Add(await PeekAsync(cancellationToken) is (byte)'"' or (byte)'{'
                ? await ReadStringAsync(cancellationToken)
                : Encoding.ASCII.GetBytes(await ReadAtomAsync(cancellationToken)));
            if (!await SkipSpaceAsync(cancellationToken))
            {
                await ReadLineEndAsync(cancellationToken);
                return values;
            }
        }
    }

    private async Task<(string? Code, string Text)> ReadStatusRestAsync(CancellationToken cancellationToken)
    {
        string? code = null;
        var text = "";
        if (await SkipSpaceAsync(cancellationToken) && await PeekAsync(cancellationToken) == '(')
        {
            code = await ReadCodeAsync(cancellationToken);
            await SkipSpaceAsync(cancellationToken);
        }

        if (await PeekAsync(cancellationToken) is (byte)'"' or (byte)'{')
        {
            text = ManageSieveResponse.Decode(await ReadStringAsync(cancellationToken));
            await SkipSpaceAsync(cancellationToken);
        }

        await ReadLineEndAsync(cancellationToken);
        return (code, text);
    }

    // The arguments of a code (a tag, a referral) are read and dropped: nothing here acts on them.
    private async Task<string> ReadCodeAsync(CancellationToken cancellationToken)
    {
        await NextAsync(cancellationToken);
        var code = await ReadAtomAsync(cancellationToken);
        while (true)
        {
            var next = await PeekAsync(cancellationToken);
            switch (next)
            {
                case (byte)')':
                    await NextAsync(cancellationToken);
                    return code.ToUpperInvariant();
                case (byte)' ':
                    await NextAsync(cancellationToken);
                    break;
                case (byte)'"' or (byte)'{':
                    await ReadStringAsync(cancellationToken);
                    break;
                default:
                    await ReadAtomAsync(cancellationToken);
                    break;
            }
        }
    }

    private async Task<ReadOnlyMemory<byte>> ReadStringAsync(CancellationToken cancellationToken) =>
        await PeekAsync(cancellationToken) == '"' ? await ReadQuotedAsync(cancellationToken) : await ReadLiteralAsync(cancellationToken);

    private async Task<ReadOnlyMemory<byte>> ReadQuotedAsync(CancellationToken cancellationToken)
    {
        await NextAsync(cancellationToken);
        var value = new List<byte>();
        while (true)
        {
            var next = await NextAsync(cancellationToken);
            switch (next)
            {
                case (byte)'"':
                    return value.ToArray();
                case (byte)'\\':
                    value.Add(await NextAsync(cancellationToken));
                    break;
                case 0 or (byte)'\r' or (byte)'\n':
                    throw Malformed("a quoted string is not closed");
                default:
                    value.Add(next);
                    break;
            }
        }
    }

    private async Task<ReadOnlyMemory<byte>> ReadLiteralAsync(CancellationToken cancellationToken)
    {
        await NextAsync(cancellationToken);
        var digits = new StringBuilder();
        while (await PeekAsync(cancellationToken) is >= (byte)'0' and <= (byte)'9' && digits.Length < 11)
        {
            digits.Append((char)await NextAsync(cancellationToken));
        }

        if (await PeekAsync(cancellationToken) == '+')
        {
            await NextAsync(cancellationToken);
        }

        if (await NextAsync(cancellationToken) != '}' || digits.Length == 0)
        {
            throw Malformed("the size of a literal is unreadable");
        }

        await ReadLineEndAsync(cancellationToken);
        var size = long.Parse(digits.ToString(), CultureInfo.InvariantCulture);
        if (size > limits.MaxLiteralBytes || size > limits.MaxResponseBytes - _responseBytes)
        {
            throw Malformed("a literal is larger than the limit");
        }

        // Memory grows with what arrives and not with what is announced.
        _responseBytes += (int)size;
        _lineBytes = 0;
        using var content = new MemoryStream();
        while (content.Length < size)
        {
            if (_position == _length)
            {
                await FillAsync(cancellationToken);
            }

            var count = (int)Math.Min(size - content.Length, _length - _position);
            content.Write(_buffer, _position, count);
            _position += count;
        }

        return content.ToArray();
    }

    private async Task<string> ReadAtomAsync(CancellationToken cancellationToken)
    {
        var atom = new StringBuilder();
        while (await PeekAsync(cancellationToken) is > (byte)' ' and < 0x7f and not ((byte)'(' or (byte)')' or (byte)'"' or (byte)'{'))
        {
            atom.Append((char)await NextAsync(cancellationToken));
        }

        return atom.Length > 0 ? atom.ToString() : throw Malformed("a word is missing");
    }

    private async Task<bool> SkipSpaceAsync(CancellationToken cancellationToken)
    {
        var skipped = false;
        while (await PeekAsync(cancellationToken) == ' ')
        {
            await NextAsync(cancellationToken);
            skipped = true;
        }

        // Some servers leave a space at the end of a line.
        return skipped && await PeekAsync(cancellationToken) != '\r';
    }

    private async Task ReadLineEndAsync(CancellationToken cancellationToken)
    {
        if (await NextAsync(cancellationToken) != '\r' || await NextAsync(cancellationToken) != '\n')
        {
            throw Malformed("a line does not end where it should");
        }
    }

    private async ValueTask<byte> PeekAsync(CancellationToken cancellationToken)
    {
        if (_position == _length)
        {
            await FillAsync(cancellationToken);
        }

        return _buffer[_position];
    }

    private async ValueTask<byte> NextAsync(CancellationToken cancellationToken)
    {
        var next = await PeekAsync(cancellationToken);
        _position++;
        if (++_lineBytes > limits.MaxLineBytes || ++_responseBytes > limits.MaxResponseBytes)
        {
            throw Malformed("a response is longer than the limit");
        }

        return next;
    }

    private async Task FillAsync(CancellationToken cancellationToken)
    {
        _position = 0;
        _length = 0;
        _length = await stream.ReadAsync(_buffer, cancellationToken);
        if (_length == 0)
        {
            throw new ManageSieveException(ManageSieveError.Unavailable, "The ManageSieve server closed the connection.");
        }
    }

    private static ManageSieveException Malformed(string what) =>
        new(ManageSieveError.Protocol, $"The answer of the ManageSieve server is not understood: {what}.");
}
