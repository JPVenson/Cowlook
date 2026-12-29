namespace Cowlook.Server.Services.Notices;

/// <summary>What the script in the browser gets to show (<c>notices.js</c>).</summary>
/// <param name="Kind"><c>mail</c>, <c>reminder</c> or <c>test</c>.</param>
/// <param name="Id">A later notice with the same id takes the place of the earlier one.</param>
/// <param name="Url">What a click opens, below the address of cowlook.</param>
/// <param name="Unread">Unread messages in the inbox, for the number on the icon, or null.</param>
internal sealed record Notice(string Kind, string Id, string Title, string Body, string Url, int? Unread = null);
