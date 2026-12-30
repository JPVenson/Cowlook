using Cowlook.Contracts;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

/// <summary>Divides a list that is ordered by sender, size or importance.</summary>
internal static class ValueGroups
{
    /// <summary>With more groups than this the list has none: a heading for every second message helps nobody.</summary>
    private const int MostGroups = 1000;

    public static IReadOnlyList<MessageGroup>? Create(IReadOnlyList<MessagePlaceDto> rows, MessageSort sort)
    {
        Func<MessagePlaceDto, string>? keyOf = sort.By switch
        {
            "from" => row => $"from:{row.SortText?.Trim()}",
            "size" => row => $"size:{SizeOf(row.SortNumber)}",
            "importance" => row => $"importance:{(row.SortNumber > 0 ? "high" : row.SortNumber < 0 ? "low" : "normal")}",
            _ => null
        };
        if (keyOf is null)
        {
            return null;
        }

        var groups = new List<MessageGroup>();
        for (var index = 0; index < rows.Count; index++)
        {
            var key = sort.PinnedFirst && rows[index].IsPinned ? "pinned" : keyOf(rows[index]);
            if (groups is [.., var last] && last.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                groups[^1] = last with { Count = last.Count + 1 };
            }
            else if (groups.Count == MostGroups)
            {
                return null;
            }
            else
            {
                groups.Add(new(key, index, 1));
            }
        }

        return groups;
    }

    internal static string SizeOf(long bytes) => bytes switch
    {
        >= 5 * 1024 * 1024 => "huge",
        >= 1024 * 1024 => "large",
        >= 100 * 1024 => "medium",
        >= 25 * 1024 => "small",
        _ => "tiny"
    };
}
