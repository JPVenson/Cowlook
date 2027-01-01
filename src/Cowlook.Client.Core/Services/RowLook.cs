using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Tells whether two answers about a row show the same. A record compares its lists by reference, and every answer has new ones.</summary>
public static class RowLook
{
    public static bool IsSame(MessageRow left, MessageRow right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        var message = left.Message with { To = right.Message.To, Categories = right.Message.Categories, Files = right.Message.Files };
        var thread = left.Thread is { } own && right.Thread is { } other ? own with { Senders = other.Senders } : left.Thread;
        return left with { Message = message, Thread = thread } == right
            && left.Message.To.SequenceEqual(right.Message.To) && left.Message.Categories.SequenceEqual(right.Message.Categories)
            && (left.Message.Files ?? []).SequenceEqual(right.Message.Files ?? []) && (left.Thread?.Senders ?? []).SequenceEqual(right.Thread?.Senders ?? []);
    }
}
