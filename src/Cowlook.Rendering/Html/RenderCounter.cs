namespace Cowlook.Rendering.Html;

/// <summary>What one run used up and removed. The budgets hold for all parts of a message together.</summary>
internal sealed class RenderCounter
{
    public int Elements { get; set; }

    public int Nodes { get; set; }

    public long AttributeChars { get; set; }

    public int StyleElements { get; set; }

    public int StyleChars { get; set; }

    public int StyleRules { get; set; }

    public int RemovedElements { get; set; }

    public int RemovedAttributes { get; set; }

    public int RemovedStyles { get; set; }

    public int Links { get; set; }

    public bool WasReduced { get; set; }
}
