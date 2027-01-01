using Cowlook.Core.Rules;

namespace Cowlook.Core.Sogo;

/// <summary>What becomes of a filter.</summary>
/// <param name="Rule">Null if cowlook has no rule that does the same.</param>
/// <param name="Notes">Constants of <see cref="SogoNotes"/>: what is not quite the same.</param>
/// <param name="Obstacle">A constant of <see cref="SogoObstacles"/>: why there is no rule.</param>
/// <param name="Detail">What the obstacle is about, for example the folder that is missing.</param>
public sealed record SogoRule(string Name, bool IsActive, MailRule? Rule, IReadOnlyList<string> Notes, string? Obstacle = null, string? Detail = null);
