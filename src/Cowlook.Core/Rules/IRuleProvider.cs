namespace Cowlook.Core.Rules;

/// <summary>
/// Rules of one account that run on the mail server. Every call asks the server; nothing is cached. All failures are
/// <see cref="FilterException"/>.
/// </summary>
public interface IRuleProvider
{
    /// <summary>As of the last answer of the server. Nothing is supported before the first one.</summary>
    RuleCapabilities Capabilities { get; }

    Task<FilterSnapshot> ReadAsync(FilterContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the rules and the switch for the previous script. With unchanged rules it brings the script up to date after a
    /// change of folders, addresses or the primary identity.
    /// </summary>
    Task<FilterSnapshot> ReplaceRulesAsync(RuleSet rules, string expectedRevision, FilterContext context, CancellationToken cancellationToken);

    Task<FilterSnapshot> ActivateAsync(ActivationRequest request, FilterContext context, CancellationToken cancellationToken);

    /// <summary>Makes cowlook's script the active one and adds what has been made of another one.</summary>
    /// <param name="expectedRevision">Of the script that is active now.</param>
    Task<FilterSnapshot> AdoptAsync(AdoptionRequest request, string expectedRevision, FilterContext context, CancellationToken cancellationToken);

    Task<FilterSnapshot> RestoreAsync(RestoreSource source, string expectedRevision, FilterContext context, CancellationToken cancellationToken);

    /// <summary>Makes the previous script the active one again. cowlook's script stays on the server, inactive.</summary>
    Task<FilterSnapshot> ReleaseAsync(string expectedRevision, FilterContext context, CancellationToken cancellationToken);
}
