using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. The same request again answers with the same task.</param>
public sealed record TaskCreateRequest([NewId] Guid Id, [NotEmptyId] Guid CalendarId, [Required] TaskDraft Task);
