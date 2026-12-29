using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Moves a whole event or task into another calendar. Within an account it keeps its id.</summary>
/// <param name="NewId">The id it gets in another account, so that the caller knows it and can send the request once more.</param>
/// <param name="Zone">Where the person is, for times without a zone if the other server does not know such.</param>
public sealed record ItemMoveRequest([NotEmptyId] Guid CalendarId, [NewId] Guid? NewId = null, [StringLength(64)] string? Zone = null);
