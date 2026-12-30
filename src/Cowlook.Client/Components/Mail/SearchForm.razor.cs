using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>
/// The conditions of a search as fields. The search field stays the truth: the form begins with what stands there, and writes there
/// what somebody could have typed.
/// </summary>
public sealed partial class SearchForm
{
    private const long Megabyte = 1024 * 1024;
    private static readonly int[] Sizes = [1, 5, 10, 25];

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>What stands in the search field.</summary>
    [Parameter] public string Search { get; set; } = "";
    [Parameter] public EventCallback<string> Searched { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private MessageFilter original = new();
    private string from = "", to = "", subject = "", words = "", file = "";
    private DateTime? after, before;
    private int megabytes;
    private bool hasAttachments, isUnread, isFlagged;

    protected override void OnInitialized() => Fill(SearchParser.Parse(Search));

    private void Fill(MessageFilter filter)
    {
        original = filter;
        (from, to, subject, words, file) = (filter.From ?? "", filter.To ?? "", filter.Subject ?? "", filter.Text ?? "", filter.FileName ?? "");
        (after, before) = (filter.After?.LocalDateTime.Date, filter.Before?.LocalDateTime.Date);
        megabytes = Sizes.LastOrDefault(size => filter.MinSize >= size * Megabyte);
        (hasAttachments, isUnread, isFlagged) = (filter.HasAttachments == true, filter.IsUnread == true, filter.IsFlagged == true);
    }

    private void Clear() => Fill(new());

    /// <summary>Conditions the form has no field for stay as they are.</summary>
    private Task SearchAsync() => Searched.InvokeAsync(SearchParser.Write(original with
    {
        From = from, To = to, Subject = subject, Text = words, FileName = file,
        After = after is { } first ? new DateTimeOffset(first) : null, Before = before is { } last ? new DateTimeOffset(last) : null,
        MinSize = megabytes == 0 ? null : megabytes * Megabyte,
        HasAttachments = hasAttachments ? true : null, IsUnread = isUnread ? true : original.IsUnread == false ? false : null, IsFlagged = isFlagged ? true : null
    }, Text.IsGerman, Search));
}
