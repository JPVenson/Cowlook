namespace Cowlook.Core.Rules;

/// <summary>The script that was active before cowlook took over. cowlook never changes it.</summary>
/// <param name="IsIncluded">It runs after cowlook's rules, for all mail they did not stop.</param>
/// <param name="Script">Null while it does not exist on the server.</param>
public sealed record PreviousScript(string Name, bool IsIncluded, FilterScript? Script)
{
    public bool IsMissing => Script is null;
}
