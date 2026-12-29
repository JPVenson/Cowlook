namespace Cowlook.Contracts;

/// <param name="State">One of <see cref="NoticeTargetStates"/>.</param>
/// <param name="Key">With which this server speaks to push services, for the browser. Null if there are no notices.</param>
/// <param name="ShowsDetails">Whether notices name sender and subject.</param>
public sealed record NoticeTargetResponse(string State, string? Key = null, bool ShowsDetails = true);
