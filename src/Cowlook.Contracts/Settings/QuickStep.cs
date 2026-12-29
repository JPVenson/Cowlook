namespace Cowlook.Contracts;

/// <summary>Several changes of messages under one name.</summary>
/// <param name="Actions">In the order they are done. Only the last one may take the messages somewhere else.</param>
public sealed record QuickStep(Guid Id, string Name, IReadOnlyList<QuickStepAction> Actions)
{
    public const int MaxCount = 20;
    public const int MaxNameLength = 50;
    public const int MaxActions = 8;
}
