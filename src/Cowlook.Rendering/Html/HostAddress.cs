namespace Cowlook.Rendering.Html;

/// <summary>Checks the addresses that the host supplies for images. A bad one is an error of the host, not of a sender.</summary>
internal static class HostAddress
{
    /// <summary>Asks the host for the address of an image.</summary>
    public static string? AskAddress<T>(Func<T, string?>? addressOf, T image) => Ask(addressOf, image) is not { Length: > 0 } address ? null
        : IsUsable(address) ? address
        : throw new HostAddressException("The host supplied an unusable image address.");

    /// <summary>Calls a function of the host. Its mistakes are not taken for a hostile mail.</summary>
    public static string? Ask<T>(Func<T, string?>? function, T argument)
    {
        try
        {
            return function?.Invoke(argument);
        }
        catch (Exception exception)
        {
            throw new HostAddressException("A function of the host failed while a body was rendered.", exception);
        }
    }

    /// <summary>Checks the prefix that goes into the content security policy of the frame.</summary>
    public static string CheckSource(string prefix) =>
        IsUsable(prefix) && Uri.TryCreate(prefix, UriKind.Absolute, out var uri) && uri is { Scheme: "http" or "https", Query: "", Fragment: "" }
            ? prefix
            : throw new ArgumentException("The image source has to be an absolute web address without query.", nameof(prefix));

    private static bool IsUsable(string address)
    {
        // Anything that could leave an attribute, a CSS string or a source expression of the policy is refused.
        var hasScheme = address.AsSpan().IndexOfAny(":/?#") is >= 0 and var end && address[end] == ':';
        return address.All(c => c is > ' ' and < '\x7f' and not ('"' or '\'' or '<' or '>' or '\\' or ';' or ',' or '(' or ')'))
            && (!hasScheme || address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || address.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
    }
}
