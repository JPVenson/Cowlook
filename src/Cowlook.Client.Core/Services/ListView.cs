using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What somebody wants to see of a folder.</summary>
/// <param name="Search">As typed. <see cref="SearchParser"/> says what can be in it.</param>
/// <param name="IsEverywhere">Whether a search looks into all folders but Junk and Trash.</param>
/// <param name="IsInBody">Whether the mail server looks into the whole messages as well.</param>
/// <param name="Filter">One of <c>all</c>, <c>unread</c>, <c>flagged</c>, <c>toMe</c>, <c>attachments</c>, <c>invitations</c>.</param>
public sealed record ListView(
    string Search = "", bool IsEverywhere = true, bool IsInBody = false, string Filter = "all", string SortBy = "receivedAt", bool IsDescending = true)
{
    public bool IsSearch => !string.IsNullOrWhiteSpace(Search);

    public bool IsPlain => !IsSearch && Filter == "all";

    public MessageFilter? ToFilter()
    {
        if (IsPlain)
        {
            return null;
        }

        var parsed = SearchParser.Parse(Search);
        return parsed with
        {
            IsInBody = IsInBody && parsed.Text is not null,
            IsUnread = Filter == "unread" ? true : parsed.IsUnread,
            IsFlagged = Filter == "flagged" ? true : parsed.IsFlagged,
            HasAttachments = Filter == "attachments" ? true : parsed.HasAttachments,
            IsToMe = Filter == "toMe" ? true : null,
            HasInvitation = Filter == "invitations" ? true : parsed.HasInvitation
        };
    }
}
