namespace Cowlook.Contracts;

/// <param name="RedirectUrl">The browser goes there, and comes back to <c>/mail</c> with the result in the address.</param>
public sealed record AccountAuthorizeResponse(string RedirectUrl);
