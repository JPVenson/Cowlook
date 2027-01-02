using Cowlook.Core.Dmarc;

namespace Cowlook.Core.Repositories;

/// <param name="Begin">Of the report.</param>
public sealed record DmarcRowDto(DateTimeOffset Begin, DateTimeOffset End, DmarcRecord Record);
