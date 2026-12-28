using Cowlook.Contracts;

namespace Cowlook.Server.Services.Sync;

/// <summary>Something for the event streams of one person: a change, or the end of a session.</summary>
/// <param name="EndedSession">Null together with a reason means every session of the person.</param>
internal sealed record ChangeNotice(ChangeEvent? Change = null, Guid? EndedSession = null, string? EndReason = null);
