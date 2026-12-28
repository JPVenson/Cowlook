using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What somebody wants to see of a folder.</summary>
/// <param name="Filter">One of <c>all</c>, <c>unread</c>, <c>flagged</c>, <c>toMe</c>, <c>attachments</c>, <c>invitations</c>.</param>
public sealed record ListView(string Search = "", string Filter = "all", string SortBy = "receivedAt", bool IsDescending = true)
{
    public bool IsPlain => Search.Length == 0 && Filter == "all";

    public MessageFilter? ToFilter() => IsPlain ? null : new(
        Text: string.IsNullOrWhiteSpace(Search) ? null : Search.Trim(),
        IsUnread: Filter == "unread" ? true : null,
        IsFlagged: Filter == "flagged" ? true : null,
        HasAttachments: Filter == "attachments" ? true : null,
        IsToMe: Filter == "toMe" ? true : null,
        HasInvitation: Filter == "invitations" ? true : null);
}
