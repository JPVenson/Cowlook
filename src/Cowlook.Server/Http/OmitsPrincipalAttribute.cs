namespace Cowlook.Server.Http;

/// <summary>Marks the one call a client makes before it knows its principal.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class OmitsPrincipalAttribute : Attribute;
