using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Adds calendars from somewhere else. They are read once before the answer, so a wrong address or password shows at once.</summary>
/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. A calendar from the web gets the same id.</param>
/// <param name="Kind"><c>web</c>, <c>server</c>, <c>holidays</c> or <c>birthdays</c>.</param>
/// <param name="Address">With <c>https</c>, or <c>webcal</c> for a calendar from the web. It may contain a secret and is never given out again.
/// For holidays it is the id of one of the <see cref="HolidayRegions"/>, for birthdays any text.</param>
/// <param name="Name">Null takes what the calendar calls itself, or the host.</param>
/// <param name="UserName">For <c>server</c>.</param>
/// <param name="Password">For <c>server</c>, best an app password. It is stored encrypted and never given out again.</param>
/// <param name="Language">For holidays and birthdays: in which their names are written.</param>
public sealed record CalendarSourceCreateRequest(
    [NewId] Guid Id,
    [NotEmptyId] Guid AccountId,
    [Required, AllowedValues("web", "server", "holidays", "birthdays")] string Kind,
    [Required, StringLength(2048)] string Address,
    [DisplayText(100)] string? Name = null,
    [DisplayText(320)] string? UserName = null,
    [StringLength(1024)] string? Password = null,
    [AllowedValues("en", "de")] string Language = "en")
{
    /// <summary>Keeps the secrets out of logs.</summary>
    public override string ToString() => nameof(CalendarSourceCreateRequest);
}
