using System.Text;
using Cowlook.Core.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Rendering.Tests;

/// <summary>The services as a host gets them, and short ways to feed them.</summary>
internal static class Services
{
    public const string ImageSource = "https://mail.example/api/v1/images/";

    private static readonly ServiceProvider Provider = new ServiceCollection()
        .AddSingleton<TimeProvider>(new StoppedClock()).AddCowlookRendering().BuildServiceProvider();

    /// <summary>The result of a test depends on the input and never on how busy the machine is.</summary>
    private sealed class StoppedClock : TimeProvider
    {
        public override long GetTimestamp() => 0;
    }

    public static RenderOptions Blocked { get; } = new()
    {
        ImageSource = ImageSource,
        InlineImageUrl = image => $"{ImageSource}parts/42/{image.PartId}"
    };

    public static RenderOptions Shown { get; } = Blocked with
    {
        RemoteImageUrl = reference => $"{ImageSource}remote/token{reference.Index}"
    };

    public static byte[] Png { get; } = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4];

    public static T Get<T>() where T : notnull => Provider.GetRequiredService<T>();

    public static BodyPart Html(string html) => new(Encoding.UTF8.GetBytes(html), BodyKind.Html, "utf-8");

    public static BodyPart Text(string text, bool isFlowed = false, bool delSp = false) =>
        new(Encoding.UTF8.GetBytes(text), isFlowed ? BodyKind.FlowedText : BodyKind.PlainText, "utf-8", delSp);

    public static RenderedBody RenderHtml(string html, RenderOptions? options = null, params InlineImage[] images) =>
        Get<IMessageRenderer>().RenderBody(new(Html(html)) { InlineImages = images }, options ?? Blocked);

    public static RenderedBody RenderText(string text, bool isFlowed = false, bool delSp = false) =>
        Get<IMessageRenderer>().RenderBody(new(Text(text, isFlowed, delSp)), Blocked);

    public static RenderedMessage Render(string message, RenderOptions? options = null) =>
        Get<IMessageRenderer>().Render(Raw(message), options ?? Blocked);

    /// <summary>A raw message. Line ends become CRLF, and characters above U+00FF are not possible.</summary>
    public static MemoryStream Raw(string message) =>
        new(Encoding.Latin1.GetBytes(message.ReplaceLineEndings("\r\n")), writable: false);

    public static OutgoingHtml CleanOutgoing(string html, OutgoingHtmlOptions? options = null) =>
        Get<IOutgoingHtmlSanitizer>().Sanitize(html, options ?? OutgoingHtmlOptions.Default);
}
