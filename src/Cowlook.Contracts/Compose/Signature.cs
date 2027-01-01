namespace Cowlook.Contracts;

/// <param name="IsTemplate">A text to insert while writing, and no signature.</param>
public sealed record Signature(Guid Id, Guid AccountId, string Name, string Html, bool IsTemplate = false)
{
    /// <summary>In the place of an id: the sender has none, whatever the account has. Null there leaves it to the account.</summary>
    public static readonly Guid None = Guid.Empty;
}
