namespace Cowlook.Contracts;

/// <summary>An address whose owner has a picture at <c>contacts/{contactId}/photo</c>.</summary>
/// <param name="Etag">Changes with the contact. As <c>v</c> in the address of the picture it keeps the browser from showing an old one.</param>
public sealed record ContactPhoto(string Address, Guid ContactId, string Etag);
