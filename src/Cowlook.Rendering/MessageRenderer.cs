using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;
using Cowlook.Rendering.Mime;

namespace Cowlook.Rendering;

internal sealed class MessageRenderer(BodyRenderer renderer) : IMessageRenderer
{
    public RenderedMessage Render(Stream message, RenderOptions options)
    {
        var source = MessageSource.Read(message);
        if (source.IsUnreadable)
        {
            return new(new() { State = RenderState.Failed, Source = RenderSource.PlainText, Html = "", Text = "" }, source.ToContent(null));
        }

        var body = Render(source.ReadPieces(), source.ReadImages(), options);
        return new(body, source.ToContent(body));
    }

    public RenderedBody RenderBody(RenderInput input, RenderOptions options) =>
        Render([new(input.Body, input.TextAlternative)], MessageSource.ById(input.InlineImages), options);

    private RenderedBody Render(IReadOnlyList<BodyRenderer.Piece> pieces, IReadOnlyDictionary<string, InlineImage> images, RenderOptions options)
    {
        var request = new PipelineRequest(RenderProfile.Read)
        {
            Images = images,
            InlineImageUrl = options.InlineImageUrl,
            RemoteImageUrl = options.RemoteImageUrl,
            MailLink = options.MailLink,
            WarnedLink = options.WarnedLink,
            WithoutLinks = options.WithoutLinks,
            ImageSource = HostAddress.CheckSource(options.ImageSource)
        };
        var outcome = renderer.Render(pieces, request, options.TextOnly);
        var body = new RenderedBody
        {
            State = outcome.State,
            Source = outcome.Source,
            Html = outcome.Result?.Html ?? "",
            Text = outcome.Text,
            IsTruncated = outcome.IsTruncated
        };
        return outcome.Result is not { } result ? body : body with
        {
            HasOwnColours = result.HasOwnColours,
            RemoteContent = result.RemoteContent,
            LinkWarnings = result.LinkWarnings,
            InlinePartIds = [.. result.InlineImages.Select(image => image.PartId)],
            Stats = result.Stats
        };
    }
}
