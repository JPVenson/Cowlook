using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>Which lines of the script came from which rule.</summary>
internal readonly record struct ScriptPart(int FirstLine, int LastLine, RuleId RuleId);
