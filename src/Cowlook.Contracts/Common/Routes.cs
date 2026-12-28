namespace Cowlook.Contracts;

/// <summary>Paths of the unified API, relative to <see cref="ApiPrefix"/> unless noted.</summary>
public static class Routes
{
    public const string ApiPrefix = "api/v1";

    public const string Session = "session";
    public const string SignOut = "session/sign-out";
    public const string EndAllSessions = "sessions/actions/end-all";
    public const string Bootstrap = "bootstrap";
    public const string Accounts = "accounts";
    public const string Folders = "folders";
    public const string Settings = "settings";
    public const string ClientErrors = "diagnostics/client-errors";

    // Exist in the development environment only.
    public const string DevelopmentMessages = "development/messages/query";
    public const string DevelopmentMessageActions = "development/messages/actions";
    public const string DevelopmentUndo = "development/messages/actions/undo";

    /// <summary>Page outside the API.</summary>
    public const string Login = "login";

    /// <summary>Page outside the API that says why somebody is not signed in.</summary>
    public const string SignedOut = "signed-out";
}
