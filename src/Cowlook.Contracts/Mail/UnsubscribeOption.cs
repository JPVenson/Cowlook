namespace Cowlook.Contracts;

/// <summary>How a newsletter wants to be left.</summary>
/// <param name="Kind"><c>oneClick</c>: cowlook does it. <c>mail</c>: a message to <paramref name="Target"/>. <c>page</c>: only a page of the sender helps.</param>
/// <param name="Target">Address of the recipient or of the page, or null for <c>oneClick</c>.</param>
/// <param name="Subject">For <c>mail</c>.</param>
public sealed record UnsubscribeOption(string Kind, string? Target = null, string? Subject = null);
