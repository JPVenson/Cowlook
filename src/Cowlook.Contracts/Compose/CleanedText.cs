namespace Cowlook.Contracts;

/// <param name="Html">What can be sent, as the editor shows it.</param>
/// <param name="Removed">Names of what cannot be sent and was left out, such as "&lt;script&gt;" or "onclick". Empty if everything is still there.</param>
public sealed record CleanedText(string Html, IReadOnlyList<string> Removed);
