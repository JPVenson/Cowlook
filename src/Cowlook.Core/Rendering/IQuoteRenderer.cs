namespace Cowlook.Core.Rendering;

/// <summary>Turns a received message into the quoted original of a reply or forward. The same rules as for <see cref="IMessageRenderer"/> hold.</summary>
public interface IQuoteRenderer
{
    RenderedQuote RenderQuote(Stream message, QuoteOptions options);

    RenderedQuote RenderQuote(RenderInput input, QuoteOptions options);
}
