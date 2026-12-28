using System.Text;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>A complete answer: the data lines and the line with the status.</summary>
/// <param name="Lines">The strings of each data line. Atoms, such as <c>ACTIVE</c>, count as strings.</param>
/// <param name="Code">Response code in upper case, for example <c>QUOTA/MAXSIZE</c>.</param>
internal sealed record ManageSieveResponse(
    IReadOnlyList<IReadOnlyList<ReadOnlyMemory<byte>>> Lines, ResponseStatus Status, string? Code, string Text)
{
    public bool HasCode(string code) => Code == code || Code?.StartsWith(code + "/", StringComparison.Ordinal) == true;

    public static string Decode(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);
}
