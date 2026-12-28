namespace Cowlook.Server.Services;

public sealed record CompletedSignIn(CreatedSession Session, string ReturnPath);
