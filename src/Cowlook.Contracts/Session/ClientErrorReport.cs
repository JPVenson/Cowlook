using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record ClientErrorReport(
    [StringLength(256)] string? Route,
    [StringLength(256)] string? ErrorType,
    [StringLength(128)] string? StackHash,
    [StringLength(64)] string? Build,
    [Range(0L, long.MaxValue)] long? DurationMs);
