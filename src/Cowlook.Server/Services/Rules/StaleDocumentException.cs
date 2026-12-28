namespace Cowlook.Server.Services.Rules;

/// <summary>The caller wants to change a document that is not the current one any more. Nothing was changed.</summary>
/// <param name="currentEtag">Version of the current one.</param>
public sealed class StaleDocumentException(string currentEtag) : Exception("The document has changed since it was read.")
{
    public string CurrentEtag { get; } = currentEtag;
}
