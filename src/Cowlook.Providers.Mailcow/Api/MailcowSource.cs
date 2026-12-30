namespace Cowlook.Providers.Mailcow.Api;

/// <summary>A server mailcow can fetch mail from.</summary>
/// <param name="Scope"><c>all</c>, <c>domain</c> or <c>user</c>: for whom it is.</param>
/// <param name="TakesPassword">Otherwise people have to agree in mailcow's own pages.</param>
internal sealed record MailcowSource(int Id, string Name, string? Description, string Scope, IReadOnlyList<string> Domains, IReadOnlyList<string> Users, bool TakesPassword);
