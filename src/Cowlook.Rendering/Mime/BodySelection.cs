using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Mime;

/// <summary>
/// Decides what of a message is its body, what is an attachment, and which images belong to the HTML. HTML wins over plain
/// text; an embedded message is always an attachment; an Outlook container (winmail.dat) is an ordinary file, whose content is listed in its place.
/// </summary>
internal sealed class BodySelection
{
    /// <summary>Text that is data for a program and never the message itself.</summary>
    private static readonly string[] DataText =
        ["text/calendar", "text/vcard", "text/x-vcard", "text/directory", "text/css", "text/csv", "text/xml", "text/rfc822-headers",
            "text/javascript"];

    /// <summary>Renditions for other programs. They repeat the message, so they are not shown at all.</summary>
    private static readonly string[] Ignored = ["text/x-amp-html", "text/watch-html"];

    private readonly List<BodySegment> _segments = [];
    private readonly List<MimeNode> _attachments = [];

    private BodySelection()
    {
    }

    public IReadOnlyList<BodySegment> Segments => _segments;

    public IReadOnlyList<MimeNode> Attachments => _attachments;

    /// <summary>The attachments that stand beside an HTML part in a related group.</summary>
    public HashSet<MimeNode> Related { get; } = [];

    public InvitationMarker? Invitation { get; private set; }

    public bool IsSigned { get; private set; }

    public bool IsEncrypted { get; private set; }

    public static BodySelection Read(MimeStructure structure)
    {
        var selection = new BodySelection();
        if (structure.Root is { } root)
        {
            selection.Visit(root);
        }

        return selection;
    }

    // The depth of the structure is limited to RenderingLimits.MaxMimeDepth.
    private void Visit(MimeNode node)
    {
        if (node.Kind == MimeNodeKind.Multipart)
        {
            VisitMultipart(node);
        }
        else if (node.Kind == MimeNodeKind.Message)
        {
            _attachments.Add(node);
        }
        else
        {
            VisitPart(node);
        }
    }

    private void VisitMultipart(MimeNode node)
    {
        switch (node.MediaType)
        {
            case "multipart/alternative":
                VisitAlternative(node);
                break;
            case "multipart/related":
                VisitRelated(node);
                break;
            case "multipart/signed":
                IsSigned = true;
                if (node.Children.Count > 0)
                {
                    Visit(node.Children[0]);
                }

                // The signature itself is of no use to a reader. Anything else is not dropped silently.
                node.Children.Skip(1).Where(child => !child.MediaType.Contains("signature", StringComparison.Ordinal)).ToList().ForEach(Visit);
                break;
            case "multipart/encrypted":
                IsEncrypted = true;
                _attachments.AddRange(node.Children.Where(child => child.Kind != MimeNodeKind.Multipart));
                break;
            default:
                node.Children.ForEach(Visit);
                break;
        }
    }

    private void VisitAlternative(MimeNode node)
    {
        var choices = node.Children.Select(child =>
        {
            var choice = new BodySelection();
            choice.Visit(child);
            return choice;
        }).ToArray();

        // The last one of the best kind, because senders order them from plain to rich.
        var best = choices.Reverse().MaxBy(choice => choice.Rank);
        var text = choices.Reverse().FirstOrDefault(choice => choice.Rank == 1)?.Segments[0].Part;
        foreach (var choice in choices)
        {
            Adopt(choice);
        }

        if (best is not { Rank: > 0 })
        {
            return;
        }

        _segments.AddRange(best.Rank == 1 || text is null
            ? best.Segments
            : best.Segments.Select((segment, index) => index == 0
                ? segment with { TextAlternative = text }
                : segment with { HasSharedAlternative = true }));
    }

    private int Rank => _segments.Any(segment => segment.IsHtml) ? 2 : _segments.Count > 0 ? 1 : 0;

    private void VisitRelated(MimeNode node)
    {
        var start = node.Parameter("start")?.Trim('<', '>');
        var root = node.Children.FirstOrDefault(child => start is not null && child.Headers.ContentId == start)
            ?? node.Children.FirstOrDefault();
        foreach (var child in node.Children)
        {
            if (child == root)
            {
                Visit(child);
            }
            else if (child.Kind != MimeNodeKind.Multipart)
            {
                _attachments.Add(child);
                if (child.Kind == MimeNodeKind.Part && child.Headers.ContentId is not null)
                {
                    Related.Add(child);
                }
            }
            else
            {
                Visit(child);
            }
        }
    }

    private void VisitPart(MimeNode node)
    {
        if (node.MediaType is "application/pkcs7-mime" or "application/x-pkcs7-mime")
        {
            var isSigned = node.Parameter("smime-type")?.StartsWith("signed", StringComparison.OrdinalIgnoreCase) == true;
            IsSigned |= isSigned;
            IsEncrypted |= !isSigned;
        }

        if (node.MediaType == "text/calendar" && node.Parameter("method") is { Length: > 0 } method)
        {
            Invitation ??= new(node.PartId, method.ToUpperInvariant() switch
            {
                "REQUEST" => InvitationKind.Invitation,
                "REPLY" => InvitationKind.Response,
                "CANCEL" => InvitationKind.Cancellation,
                _ => InvitationKind.Other
            });
        }

        if (IsBody(node))
        {
            _segments.Add(new(node));
        }
        else if (!Ignored.Contains(node.MediaType) || node.IsAttachment)
        {
            _attachments.Add(node);
        }
    }

    /// <summary>
    /// Text without a file name is part of the message. So is text that is the whole message, because some programs name it
    /// all the same.
    /// </summary>
    private static bool IsBody(MimeNode node) =>
        node.MediaType.StartsWith("text/", StringComparison.Ordinal)
        && !node.IsAttachment && !DataText.Contains(node.MediaType) && !Ignored.Contains(node.MediaType)
        && (string.IsNullOrWhiteSpace(node.FileName) || node.Parent is null);

    private void Adopt(BodySelection other)
    {
        _attachments.AddRange(other._attachments);
        Related.UnionWith(other.Related);
        Invitation ??= other.Invitation;
        IsSigned |= other.IsSigned;
        IsEncrypted |= other.IsEncrypted;
    }
}
