using Cowlook.Core.Calendar;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.groupware_account: what the calendar server says about an account.</summary>
internal sealed class GroupwareAccountEntity
{
    public required Guid AccountId { get; init; }
    public string[] UserAddresses { get; set; } = [];
    public string? OrganizerAddress { get; set; }
    public SchedulingMode OrganizerMail { get; set; }
    public SchedulingMode Replies { get; set; }
    public bool CanCreateCalendars { get; set; }
    public AccountEntity? Account { get; init; }
}
