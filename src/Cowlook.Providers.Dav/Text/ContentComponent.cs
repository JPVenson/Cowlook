namespace Cowlook.Providers.Dav.Text;

/// <summary>Everything between BEGIN and END. Lines and components inside keep their order.</summary>
internal sealed class ContentComponent(string name) : ContentNode
{
    private readonly List<ContentNode> _nodes = [];

    /// <summary>In upper case.</summary>
    public string Name { get; } = name;

    public string BeginRaw { get; init; } = "BEGIN:" + name;

    /// <summary>The original END line. Null if it is missing.</summary>
    public string? EndRaw { get; set; }

    public IReadOnlyList<ContentNode> Nodes => _nodes;

    public IEnumerable<ContentLine> Lines => _nodes.OfType<ContentLine>();

    public IEnumerable<ContentComponent> Components => _nodes.OfType<ContentComponent>();

    /// <summary>Set by the first change of this component or of one inside it.</summary>
    public bool IsChanged { get; private set; }

    public ContentLine? Find(string name) => Lines.FirstOrDefault(line => line.Name == name);

    public IEnumerable<ContentLine> FindAll(string name) => Lines.Where(line => line.Name == name);

    /// <summary>Adds what was read. This is no change.</summary>
    public void Append(ContentNode node) => _nodes.Add(node);

    public void Add(ContentNode node)
    {
        // Properties stand before the components of an event or a task.
        var index = node is ContentLine ? _nodes.FindIndex(item => item is ContentComponent) : -1;
        _nodes.Insert(index < 0 ? _nodes.Count : index, node);
        IsChanged = true;
    }

    public void InsertAfter(ContentNode? anchor, ContentNode node)
    {
        var index = anchor is null ? -1 : _nodes.IndexOf(anchor);
        if (index < 0)
        {
            Add(node);
            return;
        }

        _nodes.Insert(index + 1, node);
        IsChanged = true;
    }

    public void InsertBefore(ContentNode? anchor, ContentNode node)
    {
        var index = anchor is null ? -1 : _nodes.IndexOf(anchor);
        _nodes.Insert(index < 0 ? _nodes.Count : index, node);
        IsChanged = true;
    }

    public void Replace(ContentLine line, ContentLine replacement)
    {
        if (!ReferenceEquals(line, replacement))
        {
            _nodes[_nodes.IndexOf(line)] = replacement;
            IsChanged = true;
        }
    }

    /// <summary>Replaces the first line of this name, removes the others, or adds the line.</summary>
    public void Set(ContentLine line)
    {
        var existing = FindAll(line.Name).ToList();
        if (existing.Count == 0)
        {
            Add(line);
            return;
        }

        existing.Skip(1).ToList().ForEach(Remove);
        if (existing[0].Raw != line.Raw)
        {
            Replace(existing[0], line);
        }
    }

    public void Remove(ContentNode node) => IsChanged |= _nodes.Remove(node);

    public void RemoveAll(params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            FindAll(name).ToList().ForEach(Remove);
        }
    }

    public ContentComponent Clone()
    {
        var copy = new ContentComponent(Name) { BeginRaw = BeginRaw, EndRaw = EndRaw };
        copy._nodes.AddRange(_nodes.Select(node => node is ContentComponent component ? component.Clone() : node));
        return copy;
    }

    public bool HasChanges() => IsChanged || Components.Any(component => component.HasChanges());
}
