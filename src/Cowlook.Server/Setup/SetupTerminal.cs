using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Cowlook.Server.Setup;

/// <summary>
/// The conversation with the operator. Lines are read from the plain input, where the terminal itself takes care of corrections: the
/// image has no description of terminals, which the editor of .NET would need. Answers can also come from a pipe.
/// </summary>
/// <param name="isTyped">Whether somebody sits at a terminal. Only then a secret has to be hidden.</param>
/// <param name="variables">Answers that came with the environment, by their name.</param>
internal sealed class SetupTerminal(Stream input, TextWriter output, bool isTyped, Func<string, string?> variables)
{
    /// <remarks>The stream of <see cref="Console"/> would be the editor again.</remarks>
    public static SetupTerminal Open() => new(new FileStream(new SafeFileHandle(0, ownsHandle: false), FileAccess.Read, bufferSize: 0), Console.Out, !Console.IsInputRedirected, Environment.GetEnvironmentVariable);

    /// <summary>Whether somebody was asked something, and not only the environment.</summary>
    public bool HasAsked { get; private set; }

    public bool HasAnswer(string variable) => variables(variable) is { Length: > 0 };

    public void Write(string text = "") => output.WriteLine(text);

    /// <summary>For reports that write themselves.</summary>
    public TextWriter Output => output;

    /// <summary>Asks until the answer fits.</summary>
    /// <param name="variable">An answer under this name was given before, and nobody is asked. It has to fit as well. Null if there is no such name.</param>
    /// <param name="proposal">What an empty line stands for, or null if there is no proposal.</param>
    /// <param name="explanation">Stands before the question, if it is asked.</param>
    public string Ask(string? variable, string question, string? proposal, Regex pattern, string? explanation = null)
    {
        if (variable is not null && HasAnswer(variable))
        {
            return Take(variable, "", pattern);
        }

        if (explanation is not null)
        {
            Write(explanation);
        }

        while (true)
        {
            var answer = ReadLine($"{question}{(string.IsNullOrEmpty(proposal) ? "" : $" [{proposal}]")}: ").Trim();
            answer = answer.Length == 0 ? proposal ?? "" : answer;
            if (pattern.IsMatch(answer))
            {
                return answer;
            }

            Write($"  \"{answer}\" does not fit here.");
        }
    }

    /// <summary>For what nearly nobody has to change: only the environment can.</summary>
    public string Take(string variable, string usual, Regex pattern)
    {
        var value = HasAnswer(variable) ? variables(variable)! : usual;
        return pattern.IsMatch(value) ? value : throw new SetupStoppedException($"{variable} cannot be \"{value}\".", Configuration.ExitCodes.Usage);
    }

    public bool Confirm(string? variable, string question, string? explanation = null) => Ask(variable, question, "yes", SetupPatterns.YesOrNo(), explanation).StartsWith("y", StringComparison.OrdinalIgnoreCase);

    /// <summary>One line, as it was typed.</summary>
    public string ReadLine(string question)
    {
        HasAsked = true;
        output.Write(question);
        output.Flush();
        var line = ReadLine();
        if (!isTyped)
        {
            // Nobody has pressed Enter on the screen.
            output.WriteLine();
        }

        return line;
    }

    /// <summary>A line that is not shown. White space around it comes from copying.</summary>
    public string ReadSecret(string question)
    {
        HasAsked = true;
        output.Write(question);
        output.Flush();
        var secret = isTyped ? ReadHidden() : ReadLine();
        output.WriteLine();
        return secret.Trim();
    }

    private static string ReadHidden()
    {
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key)
            {
                case { Key: ConsoleKey.Enter } or { KeyChar: '\r' or '\n' }:
                    return text.ToString();
                case { Key: ConsoleKey.Backspace } or { KeyChar: '\b' or '\x7f' }:
                    text.Length = Math.Max(0, text.Length - 1);
                    break;
                case { KeyChar: '\x04' } when text.Length == 0:
                    throw End();
                case { KeyChar: >= ' ' }:
                    text.Append(key.KeyChar);
                    break;
            }
        }
    }

    /// <summary>Byte for byte, so that what was typed ahead is still there for the next question.</summary>
    private string ReadLine()
    {
        var line = new List<byte>();
        Span<byte> next = stackalloc byte[1];
        while (true)
        {
            if (input.Read(next) == 0)
            {
                return line.Count != 0 ? Encoding.UTF8.GetString([.. line]) : throw End();
            }

            if (next[0] == '\n')
            {
                return Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
            }

            line.Add(next[0]);
        }
    }

    private static SetupStoppedException End() => new("There are no more answers.", Configuration.ExitCodes.Unavailable);
}
