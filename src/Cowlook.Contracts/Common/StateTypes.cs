namespace Cowlook.Contracts;

/// <summary>Types of data that have a token of their own in the <see cref="StateVector"/>.</summary>
public static class StateTypes
{
    // Counted for the principal.
    public const string Account = "account";
    public const string Settings = "settings";

    // Counted for each account.
    public const string Folder = "folder";
    public const string Message = "message";
}
