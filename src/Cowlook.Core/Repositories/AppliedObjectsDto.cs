namespace Cowlook.Core.Repositories;

/// <summary>What a step of a synchronisation has changed.</summary>
/// <param name="HasSkipped">Some objects were written by somebody else meanwhile, so the calendar has to be compared once more.</param>
public sealed record AppliedObjectsDto(bool HasEvents, bool HasTasks, bool HasSkipped);
