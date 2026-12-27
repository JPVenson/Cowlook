namespace Cowlook.Core.Errors;

/// <summary>A concurrent writer stored a row with the same unique key first.</summary>
public sealed class DuplicateKeyException(Exception inner) : Exception("A row with this key already exists.", inner);
