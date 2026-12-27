namespace Cowlook.Server.Http;

/// <summary>What the host document needs before the client has started.</summary>
internal sealed record PageContext(string Nonce, string Theme, string Language);
