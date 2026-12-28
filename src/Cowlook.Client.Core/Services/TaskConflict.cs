using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>A change that was refused because somebody else changed the same thing of the task meanwhile.</summary>
/// <param name="Change">What the person wanted. It is not lost, but it is not stored either.</param>
public sealed record TaskConflict(Guid TaskId, TaskChangeRequest Change);
