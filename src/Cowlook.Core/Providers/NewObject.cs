namespace Cowlook.Core.Providers;

/// <summary>A resource to be created.</summary>
/// <param name="Name">
/// Last segment of the address without an extension. It comes from the id the client minted (D-24), so that a repeated
/// request finds what the first one stored.
/// </param>
public sealed record NewObject(string CollectionKey, string Name, PayloadFormat Format, string Raw);
