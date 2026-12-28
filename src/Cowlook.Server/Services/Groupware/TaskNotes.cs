using System.Text.RegularExpressions;
using Cowlook.Contracts;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Keeps the steps of a task as the last lines of its description: <c>- [ ] Buy paint</c>. Every calendar program shows them there
/// and none removes them, which is not true for a property of our own.
/// </summary>
internal static partial class TaskNotes
{
    public static (string? Notes, IReadOnlyList<TaskStep> Steps) Split(string? description)
    {
        var lines = (description ?? "").ReplaceLineEndings("\n").TrimEnd().Split('\n');
        var first = lines.Length;
        while (first > 0 && Step().IsMatch(lines[first - 1]))
        {
            first--;
        }

        var notes = string.Join('\n', lines[..first]).TrimEnd();
        return (notes.Length == 0 ? null : notes, [.. lines[first..].Select(line => Step().Match(line))
            .Select(match => new TaskStep(match.Groups[2].Value.Trim(), match.Groups[1].Value is "x" or "X"))]);
    }

    /// <returns>Null if there is nothing to write.</returns>
    public static string? Join(string? notes, IReadOnlyList<TaskStep> steps)
    {
        var text = (notes ?? "").ReplaceLineEndings("\n").TrimEnd();
        var list = string.Join('\n', steps.Select(step => $"- [{(step.IsCompleted ? 'x' : ' ')}] {step.Title.Trim()}"));
        return text.Length == 0 ? (list.Length == 0 ? null : list) : list.Length == 0 ? text : $"{text}\n\n{list}";
    }

    [GeneratedRegex(@"^\s*(?:[-*+]\s+)?\[([ xX])\]\s+(\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Step();
}
