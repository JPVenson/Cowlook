using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cowlook.Rendering;

/// <summary>The only way into this assembly. Everything behind the interfaces of <see cref="Cowlook.Core.Rendering"/> is internal.</summary>
public static class RenderingServiceCollectionExtensions
{
    /// <summary>Registers rendering, quoting and composing of mail. No service keeps state, so all are safe to share.</summary>
    public static IServiceCollection AddCowlookRendering(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<HtmlPipeline>();
        services.AddSingleton<BodyRenderer>();
        services.AddSingleton<IMessageRenderer, MessageRenderer>();
        services.AddSingleton<IMessageReader, MessageReader>();
        services.AddSingleton<IQuoteRenderer, QuoteRenderer>();
        services.AddSingleton<IOutgoingHtmlSanitizer, OutgoingHtmlSanitizer>();
        services.AddSingleton<IPlainTextConverter, PlainTextConverter>();
        services.AddSingleton<IMessageComposer, MessageComposer>();
        return services;
    }
}
