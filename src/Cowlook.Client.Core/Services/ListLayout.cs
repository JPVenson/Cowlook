using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// Which line of the message list shows what. A group has a heading above its rows and may be closed; a conversation may show its
/// messages below its row.
/// </summary>
/// <param name="total">Rows of the whole list.</param>
/// <param name="groups">In the order of the list, or empty.</param>
/// <param name="closed">Keys of groups that show their heading only.</param>
/// <param name="opened">Conversations that show their messages, by the position of their row.</param>
public sealed class ListLayout(int total, IReadOnlyList<MessageGroup> groups, IReadOnlySet<string> closed, IReadOnlyDictionary<int, IReadOnlyList<MessageSummary>> opened)
{
    private readonly int[] _openedPositions = [.. opened.Keys.Where(position => position < total).Order()];

    /// <summary>How many lines there are.</summary>
    public int Count => groups.Count == 0 ? LinesOf(0, total) : groups.Sum(group => 1 + LinesOf(group));

    /// <summary>The lines from a start on. Rows are still empty, only their position is known.</summary>
    public List<ListEntry> Lay(int start, int count)
    {
        var result = new List<ListEntry>(count);
        if (groups.Count == 0)
        {
            AddRows(result, 0, total, start, count);
            return result;
        }

        var line = 0;
        foreach (var group in groups)
        {
            if (result.Count >= count)
            {
                break;
            }

            var lines = LinesOf(group);
            if (line >= start)
            {
                result.Add(new(group.Position, null, group.Key, group.Count));
            }

            line++;
            if (lines != 0 && line + lines > start)
            {
                AddRows(result, group.Position, group.Count, Math.Max(0, start - line), count);
            }

            line += lines;
        }

        return result;
    }

    /// <summary>Whether a row can be seen by scrolling, or is hidden in a closed group.</summary>
    public bool IsShown(int position) => !groups.Any(group => closed.Contains(group.Key) && position >= group.Position && position < group.Position + group.Count);

    private int LinesOf(MessageGroup group) => closed.Contains(group.Key) ? 0 : LinesOf(group.Position, group.Count);

    private int LinesOf(int first, int count) => count + _openedPositions.Where(position => position >= first && position < first + count).Sum(position => opened[position].Count);

    /// <param name="skipped">Lines of these rows that lie before the first one wanted.</param>
    private void AddRows(List<ListEntry> result, int first, int rows, int skipped, int count)
    {
        var position = first;
        foreach (var next in _openedPositions.Where(next => next >= first && next < first + rows).Append(first + rows))
        {
            // Everything up to and including the open conversation is one line each, so it can be passed over at once.
            var plain = Math.Min(next + 1, first + rows) - position;
            var passed = Math.Min(skipped, plain);
            skipped -= passed;
            for (position += passed; position <= next && position < first + rows && result.Count < count; position++)
            {
                result.Add(new(position, null));
            }

            if (next == first + rows || result.Count >= count)
            {
                return;
            }

            position = next + 1;
            var children = opened[next];
            passed = Math.Min(skipped, children.Count);
            skipped -= passed;
            result.AddRange(children.Skip(passed).Take(count - result.Count).Select(child => new ListEntry(next, null, Child: child)));
        }
    }
}
