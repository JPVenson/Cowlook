namespace Cowlook.Core.Rendering;

public enum ComposeError
{
    /// <summary>Not one mailbox, or characters outside ASCII in front of the @.</summary>
    InvalidAddress,

    /// <summary>A line break, a NUL or another control character in a value that becomes a header.</summary>
    InvalidHeader,

    /// <summary>The HTML exceeds a budget or did not pass verification.</summary>
    InvalidBody
}
