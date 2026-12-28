namespace Cowlook.Contracts;

/// <param name="Reason">One of <c>textHostMismatch</c>, <c>confusableHost</c>, <c>ipHost</c>, <c>userInfo</c>.</param>
/// <param name="Host">Where the link really leads.</param>
public sealed record LinkNotice(string Reason, string Host);
