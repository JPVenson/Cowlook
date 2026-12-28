namespace Cowlook.Contracts;

/// <summary>Results in the words of RFC 8601, for example <c>pass</c>, <c>fail</c>, <c>softfail</c> or <c>none</c>. Null if a check is not named.</summary>
/// <param name="Spf">Whether the sending server may send for the domain.</param>
/// <param name="Dkim">Whether the signature of the domain fits.</param>
/// <param name="Dmarc">Whether one of the two is for the domain people see.</param>
public sealed record MessageAuthentication(string? Spf, string? Dkim, string? Dmarc);
