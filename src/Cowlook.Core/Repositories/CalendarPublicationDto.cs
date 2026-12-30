using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>A calendar that others can read at a secret address.</summary>
/// <param name="SecretHash">Finds it when somebody comes with the secret.</param>
/// <param name="ProtectedSecret">For its owner, who wants to see the address again.</param>
/// <param name="Detail"><c>everything</c>, <c>titles</c> or <c>busy</c>.</param>
/// <param name="Language">Of the word for a time in which somebody is busy.</param>
/// <param name="ReadAt">When somebody was here last. As exact as an hour.</param>
public sealed record CalendarPublicationDto(
    AccountScope Account, CalendarId CalendarId, byte[] SecretHash, byte[] ProtectedSecret, string Detail, string Language, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
