using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. The same request again answers with the same calendar.</param>
/// <param name="Color">Null lets the server choose.</param>
/// <param name="HoldsEvents">False together with <paramref name="HoldsTasks"/> makes a pure task list, where the server knows such a thing.</param>
public sealed record CalendarCreateRequest(
    [NotEmptyId] Guid Id,
    [NotEmptyId] Guid AccountId,
    [Required, DisplayText(100)] string Name,
    [ColorText] string? Color = null,
    bool HoldsEvents = true,
    bool HoldsTasks = true);
