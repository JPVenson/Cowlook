namespace Cowlook.Core.Providers;

/// <summary>A failure of a back end. Every provider reports failures in this form and no other.</summary>
/// <param name="kind">Decides what the caller does next.</param>
/// <param name="diagnostic">Sanitised text of the server: no credential and no content of a message, event or contact.</param>
/// <param name="retryAfter">The pause the server asked for.</param>
/// <param name="innerException">The cause, for the log only.</param>
public sealed class ProviderException(
    ProviderErrorKind kind, string? diagnostic = null, TimeSpan? retryAfter = null, Exception? innerException = null)
    : Exception(diagnostic is null ? $"The back end failed: {kind}." : $"The back end failed: {kind}. {diagnostic}", innerException)
{
    public ProviderErrorKind Kind { get; } = kind;

    public TimeSpan? RetryAfter { get; } = retryAfter;

    public string? Diagnostic { get; } = diagnostic;
}
