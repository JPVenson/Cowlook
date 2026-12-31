namespace Cowlook.Rendering.Html;

/// <summary>What one run used up and removed. The budgets hold for all parts of a message together.</summary>
internal sealed class RenderCounter
{
    private const int MaxNames = 12;
    private const int MaxNameLength = 40;

    private readonly List<string> _removed = [];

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

    /// <summary>What was removed, by its name in the source. A few names are enough to find the place.</summary>
    public IReadOnlyList<string> Removed => _removed;

    public void Note(string name)
    {
        if (_removed.Count < MaxNames && name.Length <= MaxNameLength && !_removed.Contains(name))
        {
            _removed.Add(name);
        }
    }
}
