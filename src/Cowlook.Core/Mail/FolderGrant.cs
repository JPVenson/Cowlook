namespace Cowlook.Core.Mail;

/// <param name="Person">What the server calls them: a login name, <c>group=…</c> or <c>anyone</c>.</param>
public sealed record FolderGrant(string Person, FolderRights Rights);
