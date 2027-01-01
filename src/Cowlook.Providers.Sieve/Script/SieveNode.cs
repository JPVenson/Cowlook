namespace Cowlook.Providers.Sieve.Script;

/// <summary>A command or a test of a script.</summary>
/// <param name="Name">In lower case.</param>
/// <param name="Block">Null for what ends with a semicolon, and for a test.</param>
/// <param name="Start">Where it begins in the text.</param>
/// <param name="End">Behind its last character.</param>
internal sealed record SieveNode(string Name, IReadOnlyList<SieveArgument> Arguments, IReadOnlyList<SieveNode> Tests, IReadOnlyList<SieveNode>? Block, int Start, int End)
{
    /// <summary>The texts without a tag before them, in their order.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Texts => [.. Arguments.Select(argument => argument.Texts).OfType<IReadOnlyList<string>>()];

    public bool Has(string tag) => Arguments.Any(argument => argument.Tag == tag);

    /// <summary>What stands behind a tag.</summary>
    public SieveArgument? After(string tag)
    {
        for (var index = 0; index + 1 < Arguments.Count; index++)
        {
            if (Arguments[index].Tag == tag)
            {
                return Arguments[index + 1];
            }
        }

        return null;
    }
}
