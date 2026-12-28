using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>How far the import of files is, and what became of them.</summary>
public sealed partial class ImportReport
{
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>What the names of the texts begin with, for example <c>Calendar.Import</c>.</summary>
    [Parameter, EditorRequired] public string Prefix { get; set; } = "";
    [Parameter] public int FileCount { get; set; }
    [Parameter] public ImportProgress? Progress { get; set; }

    /// <summary>Null as long as it is not over.</summary>
    [Parameter] public ImportOutcome? Outcome { get; set; }

    /// <summary>Puts a problem into words.</summary>
    [Parameter, EditorRequired] public Func<string, string> Explain { get; set; } = default!;

    private string? Describe(ImportProgress now) => FileCount > 1 ? Text.Format("Import.files", Text.Number(now.File + 1), Text.Number(FileCount))
        : now.Part is { Next: { } next } part ? Text.Format($"{Prefix}.progress", Text.Number(next), Text.Number(part.Total)) : null;

    private string Describe(ImportResponse done) => done.Total == 0 ? Text[$"{Prefix}.none"]
        : string.Join(' ', new (string Key, int Count)[] { ("created", done.Created), ("existing", done.Existing), ("failed", done.Failed) }
            .Where(part => part.Count > 0).Select(part => Text.Format(part.Count == 1 ? $"{Prefix}.{part.Key}.1" : $"{Prefix}.{part.Key}", Text.Number(part.Count))));
}
