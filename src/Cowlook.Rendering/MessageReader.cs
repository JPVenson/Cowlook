using Cowlook.Core.Rendering;
using Cowlook.Rendering.Mime;
using Cowlook.Rendering.Text;

namespace Cowlook.Rendering;

internal sealed class MessageReader : IMessageReader
{
    public MessageContent Read(Stream message) => MessageSource.Read(message).ToContent(null);

    public MessageLetterhead ReadLetterhead(Stream message) => LetterheadReader.Read(message);

    public string ReadPreview(Stream message)
    {
        // The text of the sender says the same as the HTML and costs less.
        var body = MessageSource.Read(message).ReadPieces().Select(piece => piece.Text ?? piece.Body);
        return body.Select(GetPreview).FirstOrDefault(preview => preview.Length > 0) ?? "";
    }

    public string GetPreview(BodyPart body)
    {
        var content = body.Content.Span[..Math.Min(body.Content.Length, TextPreview.MaxBytes)];
        var text = TextDecoder.Decode(content, body.Charset, body.Kind == BodyKind.Html);
        return body.Kind == BodyKind.Html
            ? TextPreview.FromHtml(text)
            : TextPreview.FromText(text, body.Kind == BodyKind.FlowedText, body.DelSp);
    }

    public Stream? OpenPart(Stream message, string partId) => MessageSource.Read(message).OpenPart(partId);
}
