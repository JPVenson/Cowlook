using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Takes over what other contacts have and the one does not, and deletes them.</summary>
public sealed record ContactMergeRequest([Required, IdList(20)] IReadOnlyList<Guid> ContactIds);
