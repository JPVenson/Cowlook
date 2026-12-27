namespace Cowlook.Core.Errors;

/// <summary>The id is unknown or belongs to somebody else. Callers must not be able to tell which.</summary>
public sealed class ResourceNotFoundException(string resource) : Exception($"Unknown {resource}.");
