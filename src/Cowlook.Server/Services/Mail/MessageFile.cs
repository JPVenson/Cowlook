namespace Cowlook.Server.Services.Mail;

/// <param name="Name">Safe as a file name.</param>
public sealed record MessageFile(Stream Content, string Name);
