namespace Cowlook.Contracts;

/// <summary>Whether a browser is told about news while no tab of cowlook is open.</summary>
public static class NoticeTargetStates
{
    public const string On = "on";
    public const string Off = "off";

    /// <summary>Somebody has said at the sign-in that others use this computer too.</summary>
    public const string SharedComputer = "sharedComputer";

    /// <summary>The operator does not offer it.</summary>
    public const string Unavailable = "unavailable";
}
