namespace Cowlook.Server.Services.Mail;

/// <param name="Name">Safe as a file name.</param>
/// <param name="IsSecret">It came encrypted, so nobody keeps it on the way.</param>
public sealed record MessageFile(Stream Content, string Name, bool IsSecret = false);
