namespace Cowlook.Contracts;

/// <summary>The order somebody has chosen for a folder. Without one the newest message is first.</summary>
/// <param name="By">As in <see cref="MessageSort.By"/>.</param>
public sealed record FolderSort(Guid FolderId, string By, bool IsDescending)
{
    public const int MaxCount = 100;
    public static readonly IReadOnlyList<string> Orders = ["receivedAt", "from", "subject", "size", "importance"];
}
