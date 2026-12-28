using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Somebody whose picture is known, without the picture.</summary>
public sealed record ContactPhotoDto(ContactId Id, IReadOnlyList<string> Emails, long Change);
