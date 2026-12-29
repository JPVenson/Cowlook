namespace Cowlook.Contracts;

/// <summary>An own key as a file for another program, under its passphrase.</summary>
public sealed record KeyFile(string Name, byte[] Content);
