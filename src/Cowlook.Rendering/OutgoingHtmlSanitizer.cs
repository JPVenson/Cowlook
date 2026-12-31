using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;

namespace Cowlook.Rendering;

internal sealed class OutgoingHtmlSanitizer(HtmlPipeline pipeline) : IOutgoingHtmlSanitizer
{
    public OutgoingHtml Sanitize(string html, OutgoingHtmlOptions options)
    {
        if (html.Length > RenderingLimits.MaxHtmlBytes)
        {
            return new(RenderState.TooLarge, "", WasReduced: true, [], []);
        }

        try
        {
            var result = pipeline.Run([html], new(RenderProfile.OutgoingBody) { Outgoing = options });
            return new(RenderState.Ok, result.Html, result.WasReduced, result.Removed, result.ContentIds);
        }
        catch (RenderAbortException exception)
        {
            return new(exception.State, "", WasReduced: true, [], []);
        }
    }
}
