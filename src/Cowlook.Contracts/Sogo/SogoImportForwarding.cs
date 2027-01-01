namespace Cowlook.Contracts;

/// <param name="Notes">What is not quite the same: <c>as-rule</c>, <c>keeps-copy</c>.</param>
/// <param name="Obstacle"><c>own</c> if cowlook has one already, which stays, or <c>target</c>, <c>unsupported</c>, <c>unknown</c>.</param>
public sealed record SogoImportForwarding(IReadOnlyList<string> Addresses, bool KeepCopy, IReadOnlyList<string> Notes, string? Obstacle = null, string? Detail = null);
