using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Etag">The version of the draft the person sees.</param>
/// <param name="UndoSeconds">How long sending can still be stopped.</param>
/// <param name="SendAt">Send later. The message waits on the server.</param>
public sealed record SendRequest([Required] string Etag, [Range(0, 60)] int UndoSeconds = 10, DateTimeOffset? SendAt = null);
