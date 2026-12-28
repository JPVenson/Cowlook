using System.Buffers;
using System.Globalization;
using System.Text;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>
/// Builds one command line. Arguments only get in as strings, so no name and no script can end the line and start a command.
/// </summary>
internal sealed class ManageSieveCommand
{
    // RFC 5804, section 4: longer strings have to be literals.
    private const int MaxQuotedBytes = 1024;
    private readonly ArrayBufferWriter<byte> _bytes = new();

    public ManageSieveCommand(string verb) => _bytes.Write(Encoding.ASCII.GetBytes(verb));

    public ManageSieveCommand Text(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > MaxQuotedBytes || bytes.Any(character => character is < 0x20 or 0x7f))
        {
            return Literal(bytes);
        }

        _bytes.Write(" \""u8);
        foreach (var character in bytes)
        {
            if (character is (byte)'"' or (byte)'\\')
            {
                _bytes.Write("\\"u8);
            }

            _bytes.Write([character]);
        }

        _bytes.Write("\""u8);
        return this;
    }

    /// <summary>A literal the server does not have to confirm, the only kind a client may send.</summary>
    public ManageSieveCommand Literal(ReadOnlyMemory<byte> value)
    {
        _bytes.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $" {{{value.Length}+}}\r\n")));
        _bytes.Write(value.Span);
        return this;
    }

    public ManageSieveCommand Number(long value)
    {
        _bytes.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $" {value}")));
        return this;
    }

    public byte[] ToBytes()
    {
        _bytes.Write("\r\n"u8);
        return _bytes.WrittenSpan.ToArray();
    }
}
