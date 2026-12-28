namespace Cowlook.Core.Rules;

/// <summary>The rules of an account in the order in which they run. They are read and replaced as a whole (D-71).</summary>
/// <param name="IncludePrevious">
/// Keeps the script that was active before cowlook running, after these rules. Without such a script it means nothing.
/// </param>
public sealed record RuleSet(IReadOnlyList<MailRule> Rules, bool IncludePrevious)
{
    public static RuleSet Empty { get; } = new([], IncludePrevious: false);
}
