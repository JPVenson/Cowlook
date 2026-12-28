namespace Cowlook.Contracts;

/// <summary>What the messages of a folder take. Messages cowlook has not read yet are missing.</summary>
public sealed record FolderStorage(Guid FolderId, int Messages, long Bytes);
