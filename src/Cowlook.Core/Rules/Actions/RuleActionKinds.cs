namespace Cowlook.Core.Rules;

/// <summary>Ids of the actions. They are stored, so they are never changed or reused.</summary>
public static class RuleActionKinds
{
    public const string MarkAsRead = "markAsRead";
    public const string Flag = "flag";
    public const string Categorize = "categorize";
    public const string CopyToFolder = "copyToFolder";
    public const string RedirectTo = "redirectTo";
    public const string MoveToFolder = "moveToFolder";
    public const string Delete = "delete";
    public const string MarkAsJunk = "markAsJunk";
}
