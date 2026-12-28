namespace Cowlook.Core.Errors;

/// <summary>A mail server understood the call and said no.</summary>
/// <param name="answer">What it said, for the log and for an administrator.</param>
public sealed class BackEndRefusedException(string answer, Exception? inner = null) : Exception(answer, inner);
