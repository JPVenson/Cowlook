namespace Cowlook.Contracts;

/// <summary>By name. Empty where the administrator has set none up.</summary>
public sealed record RoomList(IReadOnlyList<BookableRoom> Items);
