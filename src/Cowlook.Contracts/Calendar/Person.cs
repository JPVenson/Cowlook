namespace Cowlook.Contracts;

/// <param name="Address">A mail address. Other programs sometimes store something else, which stays as it is.</param>
public sealed record Person(string? Name, string Address);
