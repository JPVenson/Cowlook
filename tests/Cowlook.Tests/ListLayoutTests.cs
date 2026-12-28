using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Which line of the message list shows what, checked against the whole list written out.</summary>
public sealed class ListLayoutTests
{
    [Fact]
    public void Every_part_of_any_list_is_the_same_as_in_the_whole_list()
    {
        var random = new Random(20261228);
        for (var round = 0; round < 400; round++)
        {
            var groups = new List<MessageGroup>();
            var total = 0;
            for (var index = random.Next(0, 5); index > 0; index--)
            {
                var count = random.Next(1, 9);
                groups.Add(new($"g{index}", total, count));
                total += count;
            }

            total = groups.Count == 0 ? random.Next(0, 20) : total;
            var closed = groups.Where(_ => random.Next(3) == 0).Select(group => group.Key).ToHashSet();
            var opened = Enumerable.Range(0, total + 3).Where(_ => random.Next(4) == 0)
                .ToDictionary(position => position, _ => (IReadOnlyList<MessageSummary>)[.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => Message())]);
            var layout = new ListLayout(total, groups, closed, opened);
            var all = WriteOut(total, groups, closed, opened);
            Assert.Equal(all.Count, layout.Count);
            for (var start = 0; start <= all.Count + 1; start++)
            {
                var count = random.Next(1, all.Count + 3);
                Assert.Equal(all.Skip(start).Take(count), layout.Lay(start, count));
            }

            Assert.All(Enumerable.Range(0, total), position => Assert.Equal(all.Exists(entry => entry is { GroupKey: null, Child: null } && entry.Position == position), layout.IsShown(position)));
        }
    }

    private static List<ListEntry> WriteOut(int total, List<MessageGroup> groups, HashSet<string> closed, Dictionary<int, IReadOnlyList<MessageSummary>> opened)
    {
        var result = new List<ListEntry>();
        foreach (var group in groups.Count == 0 ? [new("", 0, total)] : groups)
        {
            if (groups.Count != 0)
            {
                result.Add(new(group.Position, null, group.Key, group.Count));
            }

            for (var position = group.Position; position < group.Position + group.Count && !closed.Contains(group.Key); position++)
            {
                result.Add(new(position, null));
                result.AddRange((opened.GetValueOrDefault(position) ?? []).Select(child => new ListEntry(position, null, Child: child)));
            }
        }

        return result;
    }

    private static MessageSummary Message() => new(Guid.CreateVersion7(), Guid.Empty, Guid.Empty, Guid.Empty, "mail", "Hello", null, [], 0,
        DateTimeOffset.UnixEpoch, null, 1, "", false, false, false, false, false, false, "normal", false, false, []);
}
