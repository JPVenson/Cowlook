namespace Cowlook.Server.Http;

/// <summary>
/// The problems an endpoint can answer with, beyond those the request filter and the rate limiter give everywhere.
/// The tests refuse an answer that is not declared.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
internal class ProblemsAttribute(params string[] codes) : Attribute
{
    public IReadOnlyList<string> Codes { get; } = codes;
}
