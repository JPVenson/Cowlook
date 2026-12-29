namespace Cowlook.Core.Configuration;

/// <summary>How people let cowlook into mailboxes of a provider that takes no passwords from programs.</summary>
/// <param name="ClientId">Of the application the operator has registered there.</param>
/// <param name="Authority">Base of the two addresses <c>authorize</c> and <c>token</c>.</param>
/// <param name="MailScope">What cowlook asks for to read and send mail.</param>
/// <param name="GraphScope">What it asks for to read and change calendars, contacts and tasks. Null if the operator wants mail only.</param>
public sealed record OAuthOptions(string ClientId, SecretFile ClientSecretFile, Uri Authority, string MailScope, string? GraphScope);
