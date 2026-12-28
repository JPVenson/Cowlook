namespace Cowlook.Contracts;

/// <param name="Role"><c>required</c>, <c>optional</c> or <c>informational</c>.</param>
/// <param name="Kind"><c>individual</c>, <c>group</c>, <c>resource</c>, <c>room</c> or <c>unknown</c>.</param>
/// <param name="Response">As in <see cref="EventSummary.MyResponse"/>.</param>
/// <param name="IsMe">This is the person who is signed in.</param>
public sealed record AttendeeSummary(string Address, string? Name, string Role, string Kind, string Response, bool IsMe);
