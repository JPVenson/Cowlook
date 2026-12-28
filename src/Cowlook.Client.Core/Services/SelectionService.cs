namespace Cowlook.Client.Core.Services;

public sealed class SelectionService : ISelectionService
{
    /// <summary>What an action on single rows takes, and what can be taken back.</summary>
    private const int MostRows = 1000;

    private readonly IMailService _mail;
    private readonly TimeProvider _clock;
    private readonly HashSet<Guid> _rowIds = [];
    private readonly HashSet<Guid> _except = [];
    private Guid? _last;
    private (Guid?, ListView, bool) _list;

    public SelectionService(IMailService mail, ClientSession session, TimeProvider clock)
    {
        (_mail, _clock) = (mail, clock);
        mail.ListChanged += ForgetOtherList;
        session.Ended += Clear;
    }

    public event Action? Changed;

    public IReadOnlySet<Guid> RowIds => IsWholeList ? _mail.LoadedRows.Select(row => row.RowId).Where(id => !_except.Contains(id)).ToHashSet() : _rowIds;
    public bool IsWholeList { get; private set; }
    public DateTimeOffset MadeAt { get; private set; }
    public IReadOnlyCollection<Guid> Except => _except;
    public int Count => IsWholeList ? Math.Max(0, (_mail.Total ?? 0) - _except.Count) : _rowIds.Count;

    private (Guid?, ListView, bool) ListKey => (_mail.Folder?.Id, _mail.View with { IsInBody = false }, _mail.HasConversations);

    public bool Contains(Guid rowId) => IsWholeList ? !_except.Contains(rowId) : _rowIds.Contains(rowId);

    public void Toggle(Guid rowId)
    {
        _list = ListKey;
        var rows = IsWholeList ? _except : _rowIds;
        if (!rows.Remove(rowId))
        {
            rows.Add(rowId);
        }

        _last = rowId;
        IsWholeList &= Count > 0;
        Changed?.Invoke();
    }

    public void ExtendTo(Guid rowId)
    {
        var rows = _mail.LoadedRows.Select(row => row.RowId).ToList();
        var (from, until) = (_last is { } last ? rows.IndexOf(last) : -1, rows.IndexOf(rowId));
        if (from < 0 || until < 0 || IsWholeList)
        {
            Toggle(rowId);
            return;
        }

        _list = ListKey;
        _rowIds.UnionWith(rows[Math.Min(from, until)..(Math.Max(from, until) + 1)]);
        Changed?.Invoke();
    }

    public void SelectAll()
    {
        _list = ListKey;
        _rowIds.Clear();
        _except.Clear();
        var rows = _mail.LoadedRows;
        if (rows.Count == _mail.Total && rows.Count <= MostRows)
        {
            // Then each row is known, and the action can be undone.
            IsWholeList = false;
            _rowIds.UnionWith(rows.Select(row => row.RowId));
        }
        else
        {
            // The clock of the mail server may be ahead of this one, and what is on the screen is meant in any case.
            IsWholeList = true;
            MadeAt = rows.Select(row => row.Message.ReceivedAt.AddSeconds(1)).Append(_clock.GetUtcNow()).Max();
        }

        Changed?.Invoke();
    }

    public void Clear()
    {
        var had = IsWholeList || _rowIds.Count != 0;
        (IsWholeList, _last) = (false, null);
        _rowIds.Clear();
        _except.Clear();
        if (had)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>What was ticked in one list means nothing in another.</summary>
    private void ForgetOtherList()
    {
        if ((IsWholeList || _rowIds.Count != 0) && _list != ListKey)
        {
            Clear();
        }
    }
}
