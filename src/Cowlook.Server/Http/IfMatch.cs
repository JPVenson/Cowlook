using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Http;

/// <summary>The version a change was built on.</summary>
internal static class IfMatch
{
    /// <returns>Null without a header, and <c>*</c> for any version. A header that cannot be read matches nothing.</returns>
    public static string? Read(HttpRequest request) => request.Headers.IfMatch.ToString() is not { Length: > 0 } text ? null
        : EntityTagHeaderValue.TryParse(text, out var tag) ? tag.ToString() : "\"\"";
}
