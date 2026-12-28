namespace Cowlook.Client.Core.Services;

/// <summary>Which rows of the list are ticked.</summary>
public interface ISelectionService
{
    event Action? Changed;

    IReadOnlySet<Guid> RowIds { get; }

    void Toggle(Guid rowId);

    /// <summary>Ticks everything between the row ticked last and this one.</summary>
    void ExtendTo(Guid rowId);

    /// <summary>Ticks every row that has been read.</summary>
    void SelectAll();

    void Clear();
}
