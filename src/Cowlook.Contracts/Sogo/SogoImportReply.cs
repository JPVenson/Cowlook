namespace Cowlook.Contracts;

/// <param name="Enabled">Whether it is switched on here then.</param>
/// <param name="Notes">What is not quite the same: <c>subject</c>, <c>hours</c>, <c>keeps-mail</c>, <c>off</c>.</param>
/// <param name="Obstacle"><c>own</c> if cowlook has one already, which stays.</param>
public sealed record SogoImportReply(bool Enabled, DateTimeOffset? Start, DateTimeOffset? End, string? Subject, string Text, IReadOnlyList<string> Notes, string? Obstacle = null);
