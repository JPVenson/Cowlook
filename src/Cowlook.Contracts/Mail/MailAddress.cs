namespace Cowlook.Contracts;

/// <param name="Name">Null if the sender gave none.</param>
public sealed record MailAddress(string? Name, string Address);
