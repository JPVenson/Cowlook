using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Rendering;
using Cowlook.Core.Rules;
using Cowlook.Server.Services.Compose;

namespace Cowlook.Server.Services.Rules;

/// <summary>Cleans the formatted texts of an automatic reply like those of a message, and makes the plain ones from them.</summary>
internal sealed class ReplyTexts(IOutgoingHtmlSanitizer sanitizer, IPlainTextConverter plain, HostingOptions hosting)
{
    // The mail server sends the reply by itself and has no files for it.
    private readonly OutgoingHtmlOptions _options = new() { PublicUrls = hosting.Urls, AllowsPictures = false };

    public AutomaticReply Clean(AutomaticReply reply)
    {
        var (text, html) = Clean(reply.Text, reply.Html);
        var (externalText, externalHtml) = Clean(reply.ExternalText, reply.ExternalHtml);
        return reply with { Text = text, Html = html, ExternalText = externalText, ExternalHtml = externalHtml };
    }

    /// <summary>What is shown comes from a script at the mail server, where other programs can write as well. So it is cleaned once more.</summary>
    public AutomaticReplyDocument Show(AutomaticReplyDocument document) =>
        document with { Html = Show(document.Html), ExternalHtml = Show(document.ExternalHtml) };

    private (string? Text, string? Html) Clean(string? text, string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return (text, null);
        }

        var cleaned = sanitizer.Sanitize(html, _options).OrRefuse().Html;
        return (plain.ToText(cleaned).Trim('\n'), cleaned);
    }

    private string? Show(string? html) => html is not null && sanitizer.Sanitize(html, _options) is { State: RenderState.Ok } cleaned ? cleaned.Html : null;
}
