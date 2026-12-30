namespace Cowlook.Contracts;

/// <summary>A room or a thing people of a mail server can book by inviting it.</summary>
/// <param name="Kind"><c>room</c>, or <c>resource</c> for everything else.</param>
public sealed record BookableRoom(string Address, string Name, string Kind);
