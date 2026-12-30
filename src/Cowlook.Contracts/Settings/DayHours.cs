namespace Cowlook.Contracts;

/// <summary>Working hours of one day of the week that differ from the usual ones.</summary>
/// <param name="Day"><c>monday</c> to <c>sunday</c>.</param>
/// <param name="Start"><c>HH:mm</c>.</param>
/// <param name="End"><c>HH:mm</c>, later than <paramref name="Start"/>.</param>
public sealed record DayHours(string Day, string Start, string End);
