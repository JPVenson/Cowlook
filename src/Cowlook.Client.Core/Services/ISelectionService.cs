namespace Cowlook.Client.Core.Services;

/// <summary>Which rows of the list are ticked. It ends with the list: another folder, order or search starts with nothing.</summary>
public interface ISelectionService
{
    event Action? Changed;

    /// <summary>The ticked rows, as far as they have been read.</summary>
    IReadOnlySet<Guid> RowIds { get; }

    /// <summary>Everything the list has is meant, but <see cref="Except"/>.</summary>
    bool IsWholeList { get; }

    /// <summary>When the whole list was ticked. Mail that came later is not meant.</summary>
    DateTimeOffset MadeAt { get; }

    IReadOnlyCollection<Guid> Except { get; }

    int Count { get; }

    bool Contains(Guid rowId);

    void Toggle(Guid rowId);

    /// <summary>Ticks everything between the row ticked last and this one.</summary>
    void ExtendTo(Guid rowId);

    /// <summary>Ticks everything the list has, whether it has been read or not.</summary>
    void SelectAll();

    void Clear();
}
