namespace Cowlook.Server.Setup;

/// <param name="IsHere">mailcow answers at the host this container runs on.</param>
/// <param name="ServesPages">Its web pages show the certificate of its mail server, so there is probably no other proxy in front of it.</param>
/// <param name="Address">What DNS says, or null if the name is not known.</param>
internal sealed record MailcowPlace(bool IsHere, bool ServesPages, string? Address);
