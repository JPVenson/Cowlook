namespace Cowlook.Server.Services.Operations;

/// <summary>One thing cowlook needs, and whether it works.</summary>
/// <param name="State">One of <see cref="Ok"/>, <see cref="Off"/>, <see cref="Notice"/>, <see cref="Degraded"/> and <see cref="Failed"/>.</param>
/// <param name="Detail">For the operator. It names no person and no content.</param>
internal sealed record SystemCheck(string Name, string State, string Detail)
{
    public const string Ok = "ok";

    /// <summary>Not set up. That is allowed, but somebody should know.</summary>
    public const string Off = "off";

    /// <summary>Everything works, but there is something the operator wants to know.</summary>
    public const string Notice = "notice";

    public const string Degraded = "degraded";
    public const string Failed = "failed";

    public bool IsHealthy => State is Ok or Off or Notice;
}
