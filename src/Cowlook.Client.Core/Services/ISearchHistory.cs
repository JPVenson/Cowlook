namespace Cowlook.Client.Core.Services;

/// <summary>What was searched for in this tab. It is forgotten with the tab, because searches tell much about a person.</summary>
public interface ISearchHistory
{
    /// <summary>The latest first.</summary>
    IReadOnlyList<string> Items { get; }

    void Add(string search);

    void Clear();
}
