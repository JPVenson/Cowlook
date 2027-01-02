namespace Cowlook.Contracts;

/// <param name="State">
/// <c>ok</c>, <c>missing</c>: the domain has no entry, <c>addressMissing</c>: the reports go elsewhere or nowhere, <c>notAuthorized</c>: the address is in another domain, which has to agree, or <c>unknown</c> if the DNS did not answer.
/// </param>
/// <param name="Name">Where the entry belongs: <c>_dmarc.example.org</c>.</param>
/// <param name="Text">What is there now.</param>
/// <param name="Wanted">What could be there, or null if nothing has to change.</param>
/// <param name="WantedName">Where that belongs, if it is not <paramref name="Name"/>.</param>
public sealed record DmarcRecordState(string State, string Name, string? Text, string? Wanted = null, string? WantedName = null);
