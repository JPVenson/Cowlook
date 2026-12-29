using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What somebody wants to see of a folder.</summary>
/// <param name="Search">As typed. <see cref="SearchParser"/> says what can be in it.</param>
/// <param name="IsEverywhere">Whether a search looks into all folders but Junk and Trash.</param>
/// <param name="WithSubfolders">Whether a search in one folder looks into those below it as well.</param>
/// <param name="IsAllInboxes">The inboxes of all mailboxes in one list. A search looks there if it does not look everywhere.</param>
/// <param name="IsInBody">Whether the mail server looks into the whole messages as well.</param>
/// <param name="Category">Keyword of a label, or null for all.</param>
/// <param name="Filter">One of <c>all</c>, <c>unread</c>, <c>flagged</c>, <c>toMe</c>, <c>attachments</c>, <c>invitations</c>.</param>
public sealed record ListView(
    string Search = "", bool IsEverywhere = true, bool IsInBody = false, string Filter = "all", string? Category = null, string SortBy = "receivedAt", bool IsDescending = true,
    bool WithSubfolders = false, bool IsAllInboxes = false)
{
    public bool IsSearch => !string.IsNullOrWhiteSpace(Search);

    public bool IsPlain => !IsSearch && Filter == "all" && Category is null;

    /// <summary>Whether this is what a saved search shows.</summary>
    /// <param name="folderId">The folder that is open.</param>
    public bool Shows(SavedSearch saved, Guid? folderId) =>
        Search.Trim() == saved.Search && Filter == "all" && Category is null && (saved.FolderId is null ? IsEverywhere : !IsEverywhere && !IsAllInboxes && saved.FolderId == folderId && saved.WithSubfolders == WithSubfolders);

    /// <summary>The search as somebody could have typed it, with what was chosen beside it.</summary>
    public string ToSearch(bool isGerman)
    {
        var chosen = SearchParser.Write(new(
            IsUnread: Filter == "unread" ? true : null, IsFlagged: Filter == "flagged" ? true : null, HasAttachments: Filter == "attachments" ? true : null,
            IsToMe: Filter == "toMe" ? true : null, HasInvitation: Filter == "invitations" ? true : null, Category: Category), isGerman);
        return $"{Search.Trim()} {chosen}".Trim();
    }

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
            IsToMe = Filter == "toMe" ? true : parsed.IsToMe,
            Category = Category ?? parsed.Category,
            HasInvitation = Filter == "invitations" ? true : parsed.HasInvitation
        };
    }
}
