namespace Cowlook.Server.Services;

/// <param name="Authenticator">How the person proved who they are.</param>
public readonly record struct SessionRequest(string Authenticator, bool IsSharedComputer, ClientInfo Client = default);
