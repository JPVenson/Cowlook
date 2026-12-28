using System.Text;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Sieve code under construction. Every text that is not a constant of the generator passes through <see cref="Quote"/>,
/// <see cref="Address"/> or <see cref="Block"/>, so none can end its string and become code.
/// </summary>
internal sealed class SieveCode
{
    /// <summary>A variable that holds a dollar sign. Written as <c>${cl_d}{</c>, a user's <c>${</c> stays text (RFC 5229).</summary>
    public const string DollarVariable = "cl_d";

    private readonly StringBuilder _text = new();
    private readonly HashSet<string> _extensions = new(StringComparer.Ordinal);

    public int LineCount { get; private set; }

    public bool UsesDollar { get; private set; }

    /// <summary>A rule asks whether the mailbox is addressed in To or Cc.</summary>
    public bool UsesRecipient { get; private set; }

    public IEnumerable<string> Extensions => _extensions;

    public void Require(params ReadOnlySpan<string> extensions)
    {
        foreach (var extension in extensions)
        {
            _extensions.Add(extension);
        }
    }

    public void Line(string code = "")
    {
        _text.Append(code).Append("\r\n");
        LineCount += 1 + code.AsSpan().Count('\n');
    }

    public void Append(SieveCode other)
    {
        _text.Append(other._text);
        LineCount += other.LineCount;
    }

    /// <summary>A string argument on one line.</summary>
    public string Quote(string? text)
    {
        if (text is null || !FilterText.IsSingleLine(text))
        {
            throw new InvalidModelException("A text is missing or contains control characters.");
        }

        return "\"" + ProtectVariables(text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)) + "\"";
    }

    public string QuoteList(IReadOnlyList<string> texts) => List(texts, Quote);

    /// <summary>A string that must not contain variables, because the command allows constants only.</summary>
    public string QuoteConstant(string text) => text.Contains("${", StringComparison.Ordinal)
        ? throw new InvalidModelException("A name contains the start of a variable.")
        : Quote(text);

    public string Address(string? address) => MailAddressSyntax.IsNormalized(address)
        ? Quote(address)
        : throw new InvalidModelException("An address is not in its normal form.");

    public string AddressList(IReadOnlyList<string> addresses) => List(addresses, Address);

    /// <summary>A text of any number of lines.</summary>
    public string Block(string? text)
    {
        if (text is null || !FilterText.IsMultiLine(text))
        {
            throw new InvalidModelException("A text is missing or contains control characters.");
        }

        if (!text.AsSpan().ContainsAny('\n', '\t'))
        {
            return Quote(text);
        }

        var lines = text.Split('\n').Select(line => line.StartsWith('.') ? "." + line : line);
        return "text:\r\n" + ProtectVariables(string.Join("\r\n", lines)) + "\r\n.\r\n";
    }

    /// <summary>The variable of the prelude that is "1" when the mailbox is addressed in this header.</summary>
    public string RecipientFlag(string variable)
    {
        Require(SieveExtensions.Variables);
        UsesRecipient = true;
        return $"\"${{{variable}}}\"";
    }

    public override string ToString() => _text.ToString();

    private static string List(IReadOnlyList<string> texts, Func<string, string> quote) => texts.Count > 0
        ? "[" + string.Join(", ", texts.Select(quote)) + "]"
        : throw new InvalidModelException("A list is empty.");

    private string ProtectVariables(string text)
    {
        if (!text.Contains("${", StringComparison.Ordinal))
        {
            return text;
        }

        UsesDollar = true;
        Require(SieveExtensions.Variables);
        return text.Replace("${", $"${{{DollarVariable}}}{{", StringComparison.Ordinal);
    }
}
