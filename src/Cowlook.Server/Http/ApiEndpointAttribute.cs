namespace Cowlook.Server.Http;

/// <summary>Puts an endpoint under the rules of the API: request filter, session, principal and problem documents.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class ApiEndpointAttribute : Attribute;
