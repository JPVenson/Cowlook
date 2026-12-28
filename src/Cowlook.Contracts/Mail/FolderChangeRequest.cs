namespace Cowlook.Contracts;

/// <param name="Name">Null keeps the name.</param>
/// <param name="ParentId">The new parent, or null to keep it.</param>
/// <param name="ToTopLevel">Moves the folder out of its parent.</param>
public sealed record FolderChangeRequest([FolderName] string? Name = null, Guid? ParentId = null, bool ToTopLevel = false);
