namespace Cowlook.Core.Rules;

/// <summary>Words found in a script of another program. This is a text search: a hit in a comment counts as well.</summary>
[Flags]
public enum ScriptFindings
{
    None = 0,
    Vacation = 1,
    Redirect = 2,
    Notify = 4
}
