using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>The files of a message (specs/ui-02, section 9.7). What a click does is for whoever shows the message.</summary>
public sealed partial class AttachmentCards
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<AttachmentSummary> Files { get; set; } = [];
    [Parameter, EditorRequired] public Func<AttachmentSummary, string> AddressOf { get; set; } = default!;

    /// <summary>Of one file with all of them, where there is one.</summary>
    [Parameter] public string? ArchiveAddress { get; set; }

    /// <summary>False if the message is an invitation, which has a card of its own.</summary>
    [Parameter] public bool OffersEvents { get; set; } = true;
    [Parameter] public EventCallback<AttachmentSummary> Opened { get; set; }
    [Parameter] public EventCallback<AttachmentSummary> ContactsWanted { get; set; }
    [Parameter] public EventCallback<AttachmentSummary> EventsWanted { get; set; }
}
