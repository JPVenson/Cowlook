using System.Text;
using Cowlook.Core.Calendar;

namespace Cowlook.Providers.Dav.Text;

/// <summary>
/// The lossless line model of iCalendar and vCard text (architecture/09, 7.2). Text that was not changed is written exactly
/// as it was read. After a change only the changed lines differ, line ends are CRLF and missing END lines are added.
/// </summary>
internal sealed class ContentDocument
{
    private const string LineEnd = "\r\n";

    private readonly string _original;

    private ContentDocument(string original, ContentComponent root, bool isDamaged)
    {
        _original = original;
        Root = root;
        IsDamaged = isDamaged;
    }

    /// <summary>Holds the outermost components. It has no lines of its own in the text.</summary>
    public ContentComponent Root { get; }

    /// <summary>Lines without a colon, or BEGIN and END that do not match.</summary>
    public bool IsDamaged { get; }

    public static ContentDocument Create(ContentComponent component)
    {
        var root = new ContentComponent("");
        root.Add(component);
        return new("", root, isDamaged: false);
    }

    /// <returns>Null together with the reason if a limit is exceeded or nothing in the text is a component.</returns>
    public static ContentDocument? Read(string raw, ParseLimits limits, out ParseStatus status)
    {
        status = ParseStatus.TooLarge;
        if (raw.Length > limits.MaxLength)
        {
            return null;
        }

        var root = new ContentComponent("");
        var open = new Stack<ContentComponent>([root]);
        var isDamaged = false;
        var lineCount = 0;
        var componentCount = 0;
        for (var position = raw.StartsWith('\uFEFF') ? 1 : 0; position < raw.Length;)
        {
            var (text, logical, next) = ReadLine(raw, position);
            position = next;
            if (++lineCount > limits.MaxLines || logical.Length > limits.MaxLineLength)
            {
                return null;
            }

            var line = ContentLine.Read(text, logical);
            switch (line.Name)
            {
                case "BEGIN" when open.Count > limits.MaxDepth || ++componentCount > limits.MaxComponents:
                    return null;
                case "BEGIN":
                    var component = new ContentComponent(ComponentName(line)) { BeginRaw = text };
                    open.Peek().Append(component);
                    open.Push(component);
                    break;
                case "END" when open.Any(item => item.Name.Length != 0 && item.Name == ComponentName(line)):
                    while (open.Peek().Name != ComponentName(line))
                    {
                        open.Pop();
                        isDamaged = true;
                    }

                    open.Pop().EndRaw = text;
                    break;
                default:
                    isDamaged |= line.Name == "END" || (!line.IsReadable && logical.Length != 0);
                    open.Peek().Append(line);
                    break;
            }
        }

        status = !root.Components.Any() ? ParseStatus.Failed : isDamaged || open.Count > 1 ? ParseStatus.Partial : ParseStatus.Ok;
        return status == ParseStatus.Failed ? null : new(raw, root, status == ParseStatus.Partial);
    }

    public string Write()
    {
        if (_original.Length != 0 && !Root.HasChanges())
        {
            return _original;
        }

        var result = new StringBuilder(_original.Length + 512);
        foreach (var node in Root.Nodes)
        {
            Write(result, node);
        }

        return result.ToString();
    }

    private static void Write(StringBuilder result, ContentNode node)
    {
        if (node is ContentLine line)
        {
            result.Append(RepairLineEnds(line.Raw)).Append(LineEnd);
            return;
        }

        var component = (ContentComponent)node;
        result.Append(RepairLineEnds(component.BeginRaw)).Append(LineEnd);
        foreach (var child in component.Nodes)
        {
            Write(result, child);
        }

        result.Append(RepairLineEnds(component.EndRaw ?? "END:" + component.Name)).Append(LineEnd);
    }

    private static string RepairLineEnds(string raw) => raw.Contains('\n', StringComparison.Ordinal)
        ? raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", LineEnd, StringComparison.Ordinal)
        : raw;

    private static string ComponentName(ContentLine line) => line.Value.Trim().ToUpperInvariant();

    /// <summary>Reads one line with its continuations. The end of a line is LF, with or without CR.</summary>
    private static (string Raw, string Logical, int Next) ReadLine(string text, int start)
    {
        StringBuilder? unfolded = null;
        for (var lineStart = start; ;)
        {
            var lineFeed = text.IndexOf('\n', lineStart);
            var end = lineFeed < 0 ? text.Length : lineFeed;
            var next = lineFeed < 0 ? text.Length : lineFeed + 1;
            var contentEnd = lineFeed > lineStart && text[lineFeed - 1] == '\r' ? lineFeed - 1 : end;
            unfolded?.Append(text, lineStart, contentEnd - lineStart);
            if (next >= text.Length || text[next] is not (' ' or '\t'))
            {
                var raw = text[start..contentEnd];
                return (raw, unfolded?.ToString() ?? raw, next);
            }

            unfolded ??= new StringBuilder(text, start, contentEnd - start, 256);
            lineStart = next + 1;
        }
    }
}
