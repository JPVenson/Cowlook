namespace Cowlook.Client.Core.Services.Help;

/// <summary>A paragraph, or an entry of a list.</summary>
public sealed record HelpBlock(bool IsItem, IReadOnlyList<HelpRun> Runs)
{
    public string Text => string.Concat(Runs.Select(run => run.Text));
}
