using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="ParentId">Null for the top level.</param>
public sealed record FolderCreateRequest([NotEmptyId] Guid AccountId, Guid? ParentId, [Required, FolderName] string Name);
