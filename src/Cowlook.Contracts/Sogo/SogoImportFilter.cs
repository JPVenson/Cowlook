namespace Cowlook.Contracts;

/// <param name="Rule">What becomes of it, or null if cowlook has no rule that does the same.</param>
/// <param name="IsKnown">There is such a rule already, so it is not made again.</param>
/// <param name="Notes">What is not quite the same: <c>contains</c>, <c>new-folder</c>, <c>to-trash</c>, <c>keeps-copy</c>, <c>as-rule</c>.</param>
/// <param name="Obstacle">Why there is no rule: <c>pattern</c>, <c>any-not</c>, <c>label</c>, <c>reject</c>, <c>notify</c>, <c>folder</c>, <c>foreign-folder</c>, <c>target</c>, <c>unsupported</c> or <c>unknown</c>.</param>
/// <param name="Detail">What the obstacle is about, for example the name of the folder.</param>
public sealed record SogoImportFilter(string Name, bool Enabled, RuleEntry? Rule, bool IsKnown, IReadOnlyList<string> Notes, string? Obstacle = null, string? Detail = null);
