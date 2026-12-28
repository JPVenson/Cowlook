namespace Cowlook.Core.Calendar;

/// <param name="Address">A mail address. A value that is no <c>mailto:</c> address stays as it is.</param>
/// <param name="SentBy">Who acts for this person.</param>
public sealed record Participant(string Address, string? Name, string? SentBy);
