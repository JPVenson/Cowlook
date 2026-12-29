namespace Cowlook.Contracts;

/// <param name="IsTaken">Whether the push service has taken the example. It can still take a moment until the browser shows it.</param>
public sealed record NoticeTestResponse(bool IsTaken);
