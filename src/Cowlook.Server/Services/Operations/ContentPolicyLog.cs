using Cowlook.Server.Http;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Writes to the log what the content security policy has stopped (architecture/10, section 9.2). Anybody can send a report, and a
/// report can name what somebody reads, so only the place and the kind are kept.
/// </summary>
public sealed partial class ContentPolicyLog(ILogger<ContentPolicyLog> logger)
{
    private const int MaxLength = 200;

    public void Write(ContentPolicyReport report)
    {
        // The additions of a browser are no business of cowlook, and they are most of what is ever reported.
        var directive = Clean((report.EffectiveDirective ?? report.ViolatedDirective)?.Split(' ')[0]);
        if (directive is null || IsExtension(report.SourceFile) || IsExtension(report.BlockedUri))
        {
            return;
        }

        if (report.DocumentUri?.StartsWith("about", StringComparison.OrdinalIgnoreCase) == true)
        {
            // Not even the host: the message somebody reads has chosen it.
            LogMailFrame(directive, Clean(report.BlockedUri?.Split(':')[0]));
            return;
        }

        LogPage(directive, Clean(OriginOf(report.BlockedUri)), Clean(PathOf(report.DocumentUri)), Clean(PathOf(report.SourceFile)), report.LineNumber);
    }

    private static bool IsExtension(string? address) => address?.Split(':')[0].EndsWith("-extension", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Of an address its origin. Everything else is a word like <c>inline</c>.</summary>
    private static string? OriginOf(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : address;

    private static string? PathOf(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.AbsolutePath : null;

    /// <summary>It must not be able to look like another line of the log.</summary>
    private static string? Clean(string? value) => value is null ? null : string.Concat(value.Where(character => character is >= ' ' and <= '~').Take(MaxLength));

    [LoggerMessage(961, LogLevel.Warning, "The content policy stopped {Directive} for {Blocked} at {Page}, from {Source} line {Line}.", EventName = "ContentPolicyViolation")]
    private partial void LogPage(string directive, string? blocked, string? page, string? source, int? line);

    [LoggerMessage(962, LogLevel.Error, "Something in a message got as far as the content policy, which stopped {Directive} for an address of the kind {Scheme}. The rendering should have removed it.",
        EventName = "render.csp-violation")]
    private partial void LogMailFrame(string directive, string? scheme);
}
