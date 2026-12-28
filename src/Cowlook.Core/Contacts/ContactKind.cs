namespace Cowlook.Core.Contacts;

public enum ContactKind
{
    Person,
    Organization,

    /// <summary>A distribution list. SOGo stores it in a form of its own.</summary>
    List
}
