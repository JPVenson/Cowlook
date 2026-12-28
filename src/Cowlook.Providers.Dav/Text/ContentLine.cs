namespace Cowlook.Providers.Dav.Text;

/// <summary>
/// One logical line of iCalendar or vCard text. It is immutable: a line that was read keeps its original text including
/// the folding, and every change makes a new line.
/// </summary>
internal sealed class ContentLine : ContentNode
{
    private readonly string _head;

    private ContentLine(string raw, string head, string? group, string name, IReadOnlyList<ContentParameter> parameters, string value)
    {
        Raw = raw;
        _head = head;
        Group = group;
        Name = name;
        Parameters = parameters;
        Value = value;
    }

    /// <summary>The text as it is written, folded, without the final line end.</summary>
    public string Raw { get; }

    /// <summary>The prefix that ties lines of a vCard together, for example <c>item1</c>.</summary>
    public string? Group { get; }

    /// <summary>In upper case. Empty if the line has no name, for example because it is damaged.</summary>
    public string Name { get; }

    public IReadOnlyList<ContentParameter> Parameters { get; }

    /// <summary>Everything after the colon, still escaped.</summary>
    public string Value { get; }

    public bool IsReadable => Name.Length != 0;

    public string Text => ContentText.Unescape(Value);

    /// <summary>Makes a line from an already escaped value.</summary>
    public static ContentLine Create(string name, string value, params IReadOnlyList<ContentParameter> parameters) =>
        Build(name, null, name, parameters, value);

    public static ContentLine CreateText(string name, string text, params IReadOnlyList<ContentParameter> parameters) =>
        Create(name, ContentText.Escape(text), parameters);

    /// <param name="raw">The original text without the final line end.</param>
    /// <param name="logical">The same text unfolded.</param>
    public static ContentLine Read(string raw, string logical)
    {
        var position = 0;
        while (position < logical.Length && IsNameCharacter(logical[position]))
        {
            position++;
        }

        var head = logical[..position];
        var parameters = new List<ContentParameter>();
        while (position < logical.Length && logical[position] == ';')
        {
            var end = FindParameterEnd(logical, position + 1);
            parameters.Add(ReadParameter(logical[position..end]));
            position = end;
        }

        if (head.Length == 0 || position >= logical.Length || logical[position] != ':')
        {
            return new(raw, "", null, "", [], logical);
        }

        var dot = head.LastIndexOf('.');
        return new(raw, head, dot > 0 ? head[..dot] : null, head[(dot + 1)..].ToUpperInvariant(), parameters, logical[(position + 1)..]);
    }

    public string? Parameter(string name) =>
        Parameters.FirstOrDefault(parameter => parameter.Name == name)?.Values is [var value, ..] ? value : null;

    /// <summary>All values of a parameter that may be repeated.</summary>
    public IEnumerable<string> ParameterValues(string name) =>
        Parameters.Where(parameter => parameter.Name == name).SelectMany(parameter => parameter.Values);

    public ContentLine InGroup(string group) => Build(group + "." + _head, group, Name, Parameters, Value);

    public ContentLine WithValue(string value) => value == Value ? this : Build(_head, Group, Name, Parameters, value);

    /// <summary>Replaces a parameter where it stands or appends it.</summary>
    public ContentLine WithParameter(string name, params IReadOnlyList<string> values)
    {
        if (ParameterValues(name).SequenceEqual(values, StringComparer.Ordinal))
        {
            return this;
        }

        var replacement = ContentParameter.Create(name, values);
        var index = Parameters.ToList().FindIndex(parameter => parameter.Name == name);
        var parameters = Parameters.Where((parameter, position) => parameter.Name != name || position == index)
            .Select(parameter => parameter.Name == name ? replacement : parameter).ToList();
        if (index < 0)
        {
            parameters.Add(replacement);
        }

        return Build(_head, Group, Name, parameters, Value);
    }

    public ContentLine WithoutParameter(string name) => Parameters.Any(parameter => parameter.Name == name)
        ? Build(_head, Group, Name, [.. Parameters.Where(parameter => parameter.Name != name)], Value)
        : this;

    private static ContentLine Build(
        string head, string? group, string name, IReadOnlyList<ContentParameter> parameters, string value)
    {
        // A line end inside a value would start a line of its own.
        var safeValue = value.ReplaceLineEndings(" ");
        var logical = string.Concat(parameters.Select(parameter => parameter.Source).Prepend(head)) + ":" + safeValue;
        return new(ContentText.Fold(logical), head, group, name, parameters, safeValue);
    }

    private static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.';

    /// <summary>Finds the next semicolon or colon outside quotes. Without a closing quote, quotes do not count.</summary>
    private static int FindParameterEnd(string text, int start)
    {
        var isQuoted = false;
        for (var index = start; index < text.Length; index++)
        {
            if (text[index] == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (!isQuoted && text[index] is ';' or ':')
            {
                return index;
            }
        }

        var fallback = text.AsSpan(start).IndexOfAny(';', ':');
        return fallback < 0 ? text.Length : start + fallback;
    }

    private static ContentParameter ReadParameter(string source)
    {
        var equals = source.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
        {
            // vCard 2.1 and careless writers: "TEL;CELL:..." means "TEL;TYPE=CELL:...".
            return new("TYPE", [source[1..]], source);
        }

        var values = new List<string>();
        var isQuoted = false;
        var start = equals + 1;
        for (var index = start; index <= source.Length; index++)
        {
            if (index < source.Length && source[index] == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (index == source.Length || (source[index] == ',' && !isQuoted))
            {
                values.Add(ContentParameter.Decode(source[start..index].Trim('"')));
                start = index + 1;
            }
        }

        return new(source[1..equals].ToUpperInvariant(), values, source);
    }
}
