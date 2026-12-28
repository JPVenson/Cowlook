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
    private readonly StringBuilder _shown = new();

    public ManageSieveCommand(string verb)
    {
        _bytes.Write(Encoding.ASCII.GetBytes(verb));
        _shown.Append(verb);
    }

    /// <summary>For the trace: scripts by their length, and no password.</summary>
    public string Shown => _shown.ToString();

    public ManageSieveCommand Text(string value)
    {
        _shown.Append(CultureInfo.InvariantCulture, $" \"{value.ReplaceLineEndings(" ")}\"");
        return Append(value);
    }

    public ManageSieveCommand Secret(string value)
    {
        _shown.Append(" ***");
        return Append(value);
    }

    /// <summary>A literal the server does not have to confirm, the only kind a client may send.</summary>
    public ManageSieveCommand Literal(ReadOnlyMemory<byte> value)
    {
        _shown.Append(CultureInfo.InvariantCulture, $" ({value.Length} bytes)");
        return Append(value);
    }

    private ManageSieveCommand Append(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > MaxQuotedBytes || bytes.Any(character => character is < 0x20 or 0x7f))
        {
            return Append(bytes);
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

    private ManageSieveCommand Append(ReadOnlyMemory<byte> value)
    {
        _bytes.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $" {{{value.Length}+}}\r\n")));
        _bytes.Write(value.Span);
        return this;
    }

    public ManageSieveCommand Number(long value)
    {
        _shown.Append(CultureInfo.InvariantCulture, $" {value}");
        _bytes.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $" {value}")));
        return this;
    }

    public byte[] ToBytes()
    {
        _bytes.Write("\r\n"u8);
        return _bytes.WrittenSpan.ToArray();
    }
}
