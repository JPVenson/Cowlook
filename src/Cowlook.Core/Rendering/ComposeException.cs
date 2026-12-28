namespace Cowlook.Core.Rendering;

/// <summary>The message cannot be composed as given. The text names the field and never its value.</summary>
public sealed class ComposeException(ComposeError error, string field, Exception? innerException = null)
    : Exception($"The message cannot be composed: {error} in {field}.", innerException)
{
    public ComposeError Error { get; } = error;

    /// <summary>The name of a property of <see cref="OutgoingMessage"/>.</summary>
    public string Field { get; } = field;
}
