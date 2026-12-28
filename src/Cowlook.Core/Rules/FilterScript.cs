using System.Text;

namespace Cowlook.Core.Rules;

/// <summary>A script on the mail server, byte for byte.</summary>
/// <param name="Revision">Identifies the content.</param>
public sealed record FilterScript(string Name, string Revision, ReadOnlyMemory<byte> Content, ScriptFindings Findings)
{
    public ScriptRef Reference => new(Name, Revision);

    /// <summary>For display as plain text. Bytes that are not UTF-8 appear as replacement characters.</summary>
    public string ToText() => Encoding.UTF8.GetString(Content.Span);
}
