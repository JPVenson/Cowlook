using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>An unhandled error in the browser. It never contains content of messages or settings.</summary>
public sealed record ClientErrorReport(
    [StringLength(256)] string? Route = null,
    [StringLength(256)] string? ErrorType = null,
    [StringLength(128)] string? StackHash = null,
    [StringLength(64)] string? Build = null,
    [Range(0L, long.MaxValue)] long? DurationMs = null);
