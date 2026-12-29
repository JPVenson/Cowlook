using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Cowlook.Core.Diagnostics;
using MailKit;

namespace Cowlook.Providers.Imap;

/// <summary>
/// The dialogue of an IMAP connection without what is private: the password, every literal, what a message contains and what somebody
/// searched for are replaced by their length (architecture/04, section 6.6). Names of folders stay.
/// </summary>
internal sealed partial class ImapTrace : IProtocolLogger
{
    private const int MaxLine = 2000;
    private const int EndLength = 32;
    private readonly Side _client = new(), _server = new();
    private string? _signInTag;

    public bool IsSigningIn { get; set; } = true;

    /// <summary>Null as long as nobody wants to know. It is set before the connection is made.</summary>
    public ITraceWriter? Writer { get; set; }

    /// <summary>
    /// The last answer of the server. MailKit makes one kind of failure of every refused sign-in, and whether the server was only busy
    /// shows nowhere else.
    /// </summary>
    public string LastAnswer { get; private set; } = "";

    /// <summary>MailKit tells here where a password is. This class leaves out all that is said while signing in.</summary>
    public IAuthenticationSecretDetector? AuthenticationSecretDetector { get; set; }

    public void LogConnect(Uri uri)
    {
        // The first line of the server says it.
    }

    public void LogClient(byte[] buffer, int offset, int count)
    {
        if (Writer is { } writer)
        {
            _client.Read(buffer.AsSpan(offset, count), (text, isFirst) => ShowClient(text, isFirst), writer.WriteClient);
        }
    }

    public void LogServer(byte[] buffer, int offset, int count)
    {
        if (IsSigningIn)
        {
            LastAnswer = Encoding.UTF8.GetString(buffer, offset, Math.Min(count, MaxLine));
        }

        if (Writer is { } writer)
        {
            _server.Read(buffer.AsSpan(offset, count), (text, isFirst) => ShowServer(text, isFirst), writer.WriteServer);
        }
    }

    public void Dispose()
    {
        // The writer belongs to somebody else.
    }

    /// <returns>What to write of a line, and whether the rest of the command is only counted.</returns>
    private (string Shown, bool IsRestHidden) ShowClient(string text, bool isFirst)
    {
        if (_signInTag is not null)
        {
            return ("***", true);
        }

        if (!isFirst || PrivateCommand().Match(text) is not { Success: true } command)
        {
            return (text, false);
        }

        if (command.Groups["signIn"].Success)
        {
            _signInTag = command.Groups["tag"].Value;
            return ($"{command.Value} ***", true);
        }

        return (command.Value, true);
    }

    private (string Shown, bool IsRestHidden) ShowServer(string text, bool isFirst)
    {
        if (_signInTag is not null && text.StartsWith($"{_signInTag} ", StringComparison.Ordinal))
        {
            _signInTag = null;
        }

        return isFirst && Fetched().Match(text) is { Success: true } fetched && !Marks().IsMatch(text) ? (fetched.Value, true) : (text, false);
    }

    [GeneratedRegex(@"^(?<tag>\S+) (?:(?<signIn>AUTHENTICATE|LOGIN)|(?:UID )?(?:SEARCH|SORT|THREAD))\b", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex PrivateCommand();

    [GeneratedRegex(@"^\* \d+ FETCH\b", RegexOptions.IgnoreCase)]
    private static partial Regex Fetched();

    /// <summary>An answer that has marks and numbers only, which are what one looks for in a trace.</summary>
    [GeneratedRegex("""^\* \d+ FETCH \((?:(?:UID \d+|MODSEQ \(\d+\)|RFC822\.SIZE \d+|INTERNALDATE "[^"]*"|FLAGS \([^()"{]*\)) ?)*\)$""", RegexOptions.IgnoreCase)]
    private static partial Regex Marks();

    [GeneratedRegex(@"~?\{(?<length>\d{1,18})\+?\}$", RegexOptions.ExplicitCapture)]
    private static partial Regex Literal();

    /// <summary>What one side says. A command or an answer goes on after a literal, so it can have several lines.</summary>
    private sealed class Side
    {
        private readonly List<byte> _line = [];

        /// <summary>The end of a line, where the length of a literal is. A line that is too long is cut before it.</summary>
        private readonly List<byte> _end = [];
        private long _literal, _hidden, _length;
        private string? _shown;
        private bool _isInside;

        public void Read(ReadOnlySpan<byte> data, Func<string, bool, (string Shown, bool IsRestHidden)> show, Action<string> write)
        {
            while (data.Length != 0)
            {
                if (_literal > 0)
                {
                    var skipped = (int)Math.Min(_literal, data.Length);
                    _literal -= skipped;
                    data = data[skipped..];
                    continue;
                }

                var end = data.IndexOf((byte)'\n');
                var part = end < 0 ? data : data[..end];
                _length += part.Length;
                _line.AddRange(part[..Math.Min(part.Length, Math.Max(0, MaxLine - _line.Count))]);
                _end.AddRange(part[Math.Max(0, part.Length - EndLength)..]);
                _end.RemoveRange(0, Math.Max(0, _end.Count - EndLength));
                data = end < 0 ? [] : data[(end + 1)..];
                if (end >= 0)
                {
                    Finish(show, write);
                }
            }
        }

        private void Finish(Func<string, bool, (string Shown, bool IsRestHidden)> show, Action<string> write)
        {
            var text = Encoding.UTF8.GetString([.. _line]).TrimEnd('\r');
            _literal = Literal().Match(Encoding.UTF8.GetString([.. _end]).TrimEnd('\r')) is { Success: true } literal ? long.Parse(literal.Groups["length"].Value, CultureInfo.InvariantCulture) : 0;
            if (_shown is null)
            {
                var (shown, isRestHidden) = show(text, !_isInside);
                if (isRestHidden)
                {
                    _shown = shown;
                }
                else
                {
                    write(_length > MaxLine ? $"{shown} … ({_length} bytes)" : shown);
                }
            }

            _hidden += _length + _literal;
            _isInside = _literal != 0;
            if (!_isInside)
            {
                if (_shown is not null)
                {
                    // How long a password is would say something about it.
                    write(_shown.EndsWith("***", StringComparison.Ordinal) ? _shown : $"{_shown} … ({_hidden} bytes)");
                }

                (_shown, _hidden) = (null, 0);
            }

            _line.Clear();
            _end.Clear();
            _length = 0;
        }
    }
}
