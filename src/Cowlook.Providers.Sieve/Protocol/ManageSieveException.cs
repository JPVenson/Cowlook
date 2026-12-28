namespace Cowlook.Providers.Sieve.Protocol;

/// <param name="serverText">What the server wrote. It is kept apart from the message, because nobody checked it.</param>
internal sealed class ManageSieveException(ManageSieveError error, string message, string? serverText = null, Exception? inner = null)
    : Exception(message, inner)
{
    public ManageSieveError Error { get; } = error;

    public string? ServerText { get; } = serverText;
}
