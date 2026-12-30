using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>Maps answers and network failures to the kinds all providers share (architecture/09, 4.7).</summary>
internal static class DavErrors
{
    private const int MaxDiagnosticLength = 300;

    public static ProviderException From(DavResponse response)
    {
        var kind = response.Status switch
        {
            HttpStatusCode.Unauthorized => ProviderErrorKind.AuthenticationFailed,
            HttpStatusCode.Forbidden or HttpStatusCode.Conflict when response.Violates("no-uid-conflict") => ProviderErrorKind.AlreadyExists,
            HttpStatusCode.Forbidden or HttpStatusCode.Conflict when response.Violates("max-resource-size") => ProviderErrorKind.LimitExceeded,
            HttpStatusCode.Forbidden when response.ReadError()?.HasElements != true => ProviderErrorKind.PermissionDenied,
            HttpStatusCode.NotFound or HttpStatusCode.Gone => ProviderErrorKind.NotFound,
            HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented => ProviderErrorKind.NotSupported,
            HttpStatusCode.RequestTimeout => ProviderErrorKind.Timeout,
            HttpStatusCode.RequestEntityTooLarge => ProviderErrorKind.LimitExceeded,
            HttpStatusCode.InsufficientStorage => ProviderErrorKind.QuotaExceeded,
            HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => ProviderErrorKind.Throttled,
            >= HttpStatusCode.InternalServerError => ProviderErrorKind.Transient,
            _ => ProviderErrorKind.Rejected
        };
        return new(kind, Describe(response), response.RetryAfter);
    }

    public static ProviderException From(HttpRequestException exception) => new(exception.HttpRequestError switch
    {
        HttpRequestError.SecureConnectionError => ProviderErrorKind.TlsFailure,
        HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError => ProviderErrorKind.Unreachable,
        HttpRequestError.InvalidResponse or HttpRequestError.ConfigurationLimitExceeded => ProviderErrorKind.ProtocolViolation,
        _ => ProviderErrorKind.ConnectionLost
    }, innerException: exception);

    /// <summary>
    /// Status and the text of a DAV error. SOGo names there the person who cannot be invited. Other bodies are not used.
    /// </summary>
    private static string Describe(DavResponse response)
    {
        var text = string.Concat((response.ReadError()?.Value ?? "").Where(character => !char.IsControl(character))).Trim();
        text = ReadReason(text);
        text = text.Length > MaxDiagnosticLength ? text[..MaxDiagnosticLength] : text;
        return text.Length == 0 ? $"HTTP {(int)response.Status}" : $"HTTP {(int)response.Status}: {text}";
    }

    /// <summary>SOGo puts its sentence into <c>{"reject":"…"}</c> if a room is taken or somebody wants no invitations.</summary>
    private static string ReadReason(string text)
    {
        if (!text.StartsWith("{\"reject\":", StringComparison.Ordinal))
        {
            return text;
        }

        try
        {
            return JsonNode.Parse(text)?["reject"]?.GetValue<string>().Trim() is { Length: > 0 } reason ? reason : text;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return text;
        }
    }
}
