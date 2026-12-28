namespace Cowlook.Contracts;

/// <summary>What is stored now, for a change that was built on something older. One member is there.</summary>
public sealed record CurrentState(EventDetail? Event = null, TaskDetail? Task = null, ContactDetail? Contact = null);
