using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <summary>One event of the stream. A sign of life has none of the three.</summary>
/// <param name="States">Everything at once, as the first event of a connection.</param>
/// <param name="HasEnded">The session is over.</param>
public sealed record ServerEvent(StateVector? States = null, ChangeEvent? Change = null, bool HasEnded = false);
