
namespace Cowlook.Core.Repositories;

/// <param name="Revision">The revision of the draft it holds.</param>
public sealed record DraftCopyDto(string Path, long UidValidity, long Uid, int Revision);
