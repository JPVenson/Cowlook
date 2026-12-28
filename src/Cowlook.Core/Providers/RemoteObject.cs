namespace Cowlook.Core.Providers;

/// <summary>One stored resource as the server delivers it.</summary>
/// <param name="Key">Opaque; unique inside the account.</param>
/// <param name="Version">Opaque; the precondition of the next write. Null if the server names none.</param>
/// <param name="Raw">The whole text. It is stored as it is and changed only through an editor.</param>
public sealed record RemoteObject(string Key, string? Version, PayloadFormat Format, string Raw);
