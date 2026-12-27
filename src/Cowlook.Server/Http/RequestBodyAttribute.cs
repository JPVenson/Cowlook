namespace Cowlook.Server.Http;

/// <summary>Names the contract of a body that the action reads as raw JSON.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequestBodyAttribute(Type type) : Attribute
{
    public Type Type { get; } = type;
}
