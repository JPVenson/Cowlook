using System.Text.Json;

namespace Cowlook.Client.Core.Services;

internal static class RequestFailure
{
    /// <summary>Whether a request failed for a reason the user can be told about. Anything else is a bug.</summary>
    public static bool Matches(Exception exception) =>
        exception is HttpRequestException or JsonException or OperationCanceledException;
}
