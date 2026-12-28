using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Script;

namespace Cowlook.Providers.Sieve;

/// <summary>The scripts of a mailbox at one moment, and what cowlook makes of them.</summary>
/// <param name="Active">The script that filters mail, or null.</param>
/// <param name="Own">cowlook's script, active or not, or null.</param>
/// <param name="Model">What <paramref name="Own"/> says it was generated from, or null when that is unreadable.</param>
/// <param name="IsGenuine"><paramref name="Own"/> does what <paramref name="Model"/> says.</param>
/// <param name="Previous">The script named in <paramref name="Model"/>, or null when there is none on the server.</param>
internal sealed record MailboxScripts(
    FilterState State, FilterScript? Active, FilterScript? Own, ScriptModel? Model, bool IsGenuine, FilterScript? Previous)
{
    public string Revision => Active?.Revision ?? FilterSnapshot.NoScript;

    /// <summary>The model where it can be shown to a user as cowlook's rules.</summary>
    public ScriptModel? VisibleModel => State is FilterState.Managed or FilterState.ManagedInactive ? Model : null;

    public bool IsSameAs(MailboxScripts other) => Active?.Reference == other.Active?.Reference && Own?.Reference == other.Own?.Reference;

    public FilterScript? Find(string? name) => name is null ? null : new[] { Active, Previous }.FirstOrDefault(script => script?.Name == name);
}
