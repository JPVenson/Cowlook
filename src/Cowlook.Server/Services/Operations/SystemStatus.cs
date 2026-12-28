namespace Cowlook.Server.Services.Operations;

/// <summary>What the public status hides (architecture/12, section 7.2).</summary>
/// <param name="State"><c>ok</c> or <c>degraded</c>.</param>
/// <param name="Numbers">Null if the database does not answer.</param>
internal sealed record SystemStatus(string State, string Version, DateTimeOffset StartedAt, IReadOnlyList<SystemCheck> Checks, SystemNumbers? Numbers)
{
    public const string Ok = "ok";
    public const string Degraded = "degraded";
}
