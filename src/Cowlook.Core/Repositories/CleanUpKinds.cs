namespace Cowlook.Core.Repositories;

public static class CleanUpKinds
{
    /// <summary>What is older than some days.</summary>
    public const string Older = "older";

    /// <summary>Everything of one sender but the newest message.</summary>
    public const string Newest = "newest";
}
