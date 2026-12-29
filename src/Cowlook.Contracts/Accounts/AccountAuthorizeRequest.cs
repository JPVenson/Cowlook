using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Somebody wants to let cowlook into a mailbox of a provider that takes no passwords from programs.</summary>
/// <param name="BackendId">One of <see cref="LinkableServer.Id"/> whose <see cref="LinkableServer.SignIn"/> is <c>redirect</c>.</param>
/// <param name="AccountId">An added mailbox that needs a new consent. Null for another mailbox.</param>
public sealed record AccountAuthorizeRequest([Required, StringLength(32)] string BackendId, Guid? AccountId = null);
