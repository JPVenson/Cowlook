using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Adds a mailbox of another server. cowlook signs in to it once before the answer, so a wrong password shows at once.</summary>
/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. It becomes the id of the account.</param>
/// <param name="BackendId">One of <see cref="LinkableServer.Id"/>.</param>
/// <param name="UserName">What the server wants to sign in with. Null for the address.</param>
/// <param name="Password">Best an app password. It is stored encrypted and never given out again.</param>
public sealed record AccountLinkRequest(
    [NewId] Guid Id,
    [Required, StringLength(32)] string BackendId,
    [Required, DisplayText(320)] string Address,
    [Required, StringLength(1024)] string Password,
    [DisplayText(320)] string? UserName = null)
{
    /// <summary>Keeps the password out of logs.</summary>
    public override string ToString() => nameof(AccountLinkRequest);
}
