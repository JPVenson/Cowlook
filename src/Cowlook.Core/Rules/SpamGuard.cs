namespace Cowlook.Core.Rules;

/// <summary>
/// The header by which the mail server marks spam. Marked mail skips everything cowlook generates, so that the server's own
/// filter still files it into Junk.
/// </summary>
public sealed record SpamGuard(string Header, string Value)
{
    public static SpamGuard Mailcow { get; } = new("X-Spam-Flag", "YES");
}
