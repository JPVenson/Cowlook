using System.Diagnostics.CodeAnalysis;

namespace Cowlook.Client.Core.Services;

/// <summary>Recognises a line after the list was read again, so that the view stays where it was when mail arrives.</summary>
public sealed class ListEntryComparer : IEqualityComparer<ListEntry>
{
    public static readonly ListEntryComparer Instance = new();

    public bool Equals(ListEntry? x, ListEntry? y) => ReferenceEquals(x, y) || (x is not null && y is not null && KeyOf(x) == KeyOf(y));

    public int GetHashCode([DisallowNull] ListEntry obj) => KeyOf(obj).GetHashCode();

    private static (string?, Guid?, Guid?) KeyOf(ListEntry entry) => (entry.GroupKey, entry.Row?.RowId, entry.Child?.Id);
}
