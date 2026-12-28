using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <param name="Extensions">What the server must support.</param>
internal sealed record GeneratedScript(byte[] Content, IReadOnlyList<string> Extensions, IReadOnlyList<ScriptPart> Parts)
{
    public RuleId? RuleAt(int line)
    {
        foreach (var part in Parts)
        {
            if (line >= part.FirstLine && line <= part.LastLine)
            {
                return part.RuleId;
            }
        }

        return null;
    }
}
