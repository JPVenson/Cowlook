using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Gives a source another address or password, because the old one is no longer valid. A member that is missing stays as it is.</summary>
public sealed record CalendarSourceChangeRequest(
    [StringLength(2048)] string? Address = null,
    [DisplayText(320)] string? UserName = null,
    [StringLength(1024)] string? Password = null)
{
    /// <summary>Keeps the secrets out of logs.</summary>
    public override string ToString() => nameof(CalendarSourceChangeRequest);
}
