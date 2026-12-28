namespace Cowlook.Client.Core.Services;

public sealed class SelectionService : ISelectionService
{
    private readonly IMailService _mail;
    private readonly HashSet<Guid> _rowIds = [];
    private Guid? _last;

    public SelectionService(IMailService mail, ClientSession session)
    {
        _mail = mail;
        session.Ended += Clear;
    }

    public event Action? Changed;

    public IReadOnlySet<Guid> RowIds => _rowIds;

    public void Toggle(Guid rowId)
    {
        if (!_rowIds.Remove(rowId))
        {
            _rowIds.Add(rowId);
        }

        _last = rowId;
        Changed?.Invoke();
    }

    public void ExtendTo(Guid rowId)
    {
        var rows = _mail.LoadedRows.Select(row => row.RowId).ToList();
        var (from, until) = (_last is { } last ? rows.IndexOf(last) : -1, rows.IndexOf(rowId));
        if (from < 0 || until < 0)
        {
            Toggle(rowId);
            return;
        }

        _rowIds.UnionWith(rows[Math.Min(from, until)..(Math.Max(from, until) + 1)]);
        Changed?.Invoke();
    }

    public void SelectAll()
    {
        _rowIds.UnionWith(_mail.LoadedRows.Select(row => row.RowId));
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (_rowIds.Count != 0)
        {
            _rowIds.Clear();
            Changed?.Invoke();
        }

        _last = null;
    }
}
