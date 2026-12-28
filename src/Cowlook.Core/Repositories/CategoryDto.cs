namespace Cowlook.Core.Repositories;

/// <param name="Name">Null for one of the usual five.</param>
public sealed record CategoryDto(string Keyword, string? Name, string Color);
