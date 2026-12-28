namespace Cowlook.Contracts;

/// <summary>What somebody else may do with a calendar. Its tasks count like events.</summary>
/// <param name="Person">Their address, or <see cref="ShareLevels.Everybody"/>. It identifies the entry.</param>
/// <param name="Kind"><c>person</c>, <c>group</c> or <c>everybody</c>.</param>
/// <param name="Name">As the server knows them.</param>
/// <param name="Normal">Of <see cref="ShareLevels"/>, for entries that are neither private nor confidential.</param>
/// <param name="CanCreate">They can add entries.</param>
/// <param name="CanDelete">They can delete entries.</param>
public sealed record CalendarShare(
    string Person, string Kind, string? Name, string Normal, string Private, string Confidential, bool CanCreate, bool CanDelete);
