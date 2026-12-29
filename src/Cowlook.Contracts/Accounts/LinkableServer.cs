namespace Cowlook.Contracts;

/// <summary>A mail server the operator lets people add accounts of.</summary>
/// <param name="Id">For <see cref="AccountLinkRequest.BackendId"/>.</param>
/// <param name="HasRules">Rules, automatic replies and forwarding work there as well.</param>
/// <param name="HasCalendars">Calendars, tasks and contacts come along with the mailbox.</param>
/// <param name="SignIn">
/// <c>password</c> for <see cref="AccountLinkRequest"/>, <c>redirect</c> if the person agrees at the provider (<see cref="AccountAuthorizeRequest"/>).
/// </param>
public sealed record LinkableServer(string Id, string Name, bool HasRules, bool HasCalendars, string SignIn = "password");
