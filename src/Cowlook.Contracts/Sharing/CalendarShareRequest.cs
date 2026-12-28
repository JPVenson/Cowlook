using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Gives somebody these rights and no others.</summary>
/// <param name="Person">The address of a mailbox of the same mail server, or <see cref="ShareLevels.Everybody"/>.</param>
/// <param name="Normal">Of <see cref="ShareLevels"/>, as are the next two.</param>
public sealed record CalendarShareRequest(
    [Required, DisplayText(320)] string Person,
    [Required, AllowedValues(ShareLevels.None, ShareLevels.Busy, ShareLevels.Read, ShareLevels.Respond, ShareLevels.Write)] string Normal,
    [Required, AllowedValues(ShareLevels.None, ShareLevels.Busy, ShareLevels.Read, ShareLevels.Respond, ShareLevels.Write)] string Private,
    [Required, AllowedValues(ShareLevels.None, ShareLevels.Busy, ShareLevels.Read, ShareLevels.Respond, ShareLevels.Write)] string Confidential,
    bool CanCreate = false,
    bool CanDelete = false);
