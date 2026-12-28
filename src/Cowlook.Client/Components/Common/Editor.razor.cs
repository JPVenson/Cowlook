using System.Text.Json;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>
/// Writes formatted text. It lives in a document of its own, so that neither side's styles reach the other. Scripts cannot run
/// there because of the content policy, and the server cleans every version it stores.
/// </summary>
public sealed partial class Editor : IAsyncDisposable
{
    private static readonly EditorTool[] Tools =
    [
        new("undo", "Undo", "undo"), new("redo", "Redo", "redo"),
        new("bold", "Bold", "bold", IsToggle: true, StartsGroup: true), new("italic", "Italic", "italic", IsToggle: true),
        new("underline", "Underline", "underline", IsToggle: true), new("strikeThrough", "Strikethrough", "strikethrough", IsToggle: true),
        new("insertUnorderedList", "BulletedList", "bullets", IsToggle: true, StartsGroup: true), new("insertOrderedList", "NumberedList", "numbers", IsToggle: true),
        new("outdent", "Outdent", "outdent"), new("indent", "Indent", "indent"),
        new("justifyLeft", "AlignLeft", "alignLeft", StartsGroup: true), new("justifyCenter", "AlignCentre", "alignCentre", IsToggle: true), new("justifyRight", "AlignRight", "alignRight", IsToggle: true),
        new("formatBlock", "QuoteParagraph", "quote", StartsGroup: true, Value: "blockquote"), new("insertHorizontalRule", "HorizontalLine", "line"), new("removeFormat", "ClearFormatting", "clearFormat")
    ];

    // Written for a white page. Recipients see exactly these.
    private static readonly (string Label, string Value)[] Palette =
    [
        ("ColourBlack", "#000000"), ("ColourGrey", "#5f6b7a"), ("ColourRed", "#c0392b"), ("ColourOrange", "#c55a11"), ("ColourGreen", "#2e7d32"),
        ("ColourTeal", "#00757f"), ("ColourBlue", "#1f5fbf"), ("ColourPurple", "#7030a0")
    ];

    private static readonly (string Label, string Value)[] Markers =
        [("ColourNone", "transparent"), ("ColourYellow", "#fff59d"), ("ColourGreen", "#c8f0c8"), ("ColourBlue", "#cfe5ff"), ("ColourRed", "#ffd4d4")];

    private static readonly (string Label, string Value)[] Families =
        [("FontSans", "Arial, Helvetica, sans-serif"), ("FontSerif", "Georgia, 'Times New Roman', serif"), ("FontMono", "Consolas, 'Courier New', monospace")];

    private static readonly int[] PointSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36];

    private readonly HashSet<string> active = [];
    private DotNetObjectReference<Editor>? reference;
    private ScriptModule? module;
    private ElementReference frame, tools;
    private int? shownVersion;
    private string? link;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>For screen readers.</summary>
    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter] public string Html { get; set; } = "";

    /// <summary>Another number loads <see cref="Html"/> anew. While somebody types, the text only goes the other way.</summary>
    [Parameter] public int Version { get; set; }
    [Parameter] public EventCallback<string> HtmlChanged { get; set; }

    /// <summary><c>send</c>, <c>save</c> or <c>close</c>, by their keys.</summary>
    [Parameter] public EventCallback<string> Command { get; set; }
    [Parameter] public EventCallback<IReadOnlyList<PickedFile>> FilesAdded { get; set; }
    [Parameter] public Action<int, int>? Progressed { get; set; }
    [Parameter] public Action<int, DraftAttachment?, string?>? Uploaded { get; set; }

    /// <summary>More buttons at the end of the toolbar.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    private bool IsBusyWithDrop { get; set; }

    private IReadOnlyList<MenuItem> Sizes => [.. PointSizes.Select(size =>
        new MenuItem("compose.format.size.to", $"{size}", () => ExecuteAsync("size", $"{size}pt")))];

    private IReadOnlyList<MenuItem> Fonts => [.. Families.Select(font => new MenuItem("compose.format.font.to", Text[font.Label], () => ExecuteAsync("fontName", font.Value)))];

    private IReadOnlyList<MenuItem> Colours => [.. Palette.Select(colour => new MenuItem("compose.format.colour.to", Text[colour.Label], () => ExecuteAsync("foreColor", colour.Value), Colour: colour.Value))];

    private IReadOnlyList<MenuItem> Highlights => [.. Markers.Select(colour => new MenuItem("compose.format.highlight.to", Text[colour.Label], () => ExecuteAsync("hiliteColor", colour.Value), Colour: colour.Value))];

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("close", frame);
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    public Task FocusAsync() => module?.RunAsync("focus", frame) ?? Task.CompletedTask;

    /// <summary>The text as it stands now, including what was typed a moment ago.</summary>
    public Task<string> ReadAsync() => module?.GetAsync("read", Html, frame) ?? Task.FromResult(Html);

    /// <summary>What the person has written, without signature and quote.</summary>
    public Task<string> ReadOwnTextAsync() => module?.GetAsync("readOwnText", "", frame) ?? Task.FromResult("");

    public Task PickFilesAsync(bool isInline) => module?.RunAsync("pick", frame, isInline) ?? Task.CompletedTask;

    /// <summary>Files dropped anywhere on the element are added, and the keys of <see cref="Command"/> work in all of it.</summary>
    public Task WatchAsync(ElementReference host) => module?.RunAsync("watch", frame, host) ?? Task.CompletedTask;

    public Task UploadAsync(int key, UploadTarget target) => module?.RunAsync("upload", frame, key, target.Address, target.Headers) ?? Task.CompletedTask;

    public Task ForgetFileAsync(int key) => module?.RunAsync("forget", key) ?? Task.CompletedTask;

    public Task InsertPictureAsync(string address, string name) => module?.RunAsync("insertPicture", frame, address, name) ?? Task.CompletedTask;

    /// <summary>Puts another signature in the place of the old one, unless somebody has changed that.</summary>
    /// <param name="isForced">The person has chosen it, so it replaces whatever is there.</param>
    public Task SetSignatureAsync(string? html, bool isForced) => module?.RunAsync("setSignature", frame, html ?? "", isForced) ?? Task.CompletedTask;

    /// <summary>Asks before the page is left while something is not stored.</summary>
    public Task GuardAsync(bool isNeeded) => module?.RunAsync("guard", isNeeded) ?? Task.CompletedTask;

    [JSInvokable]
    public Task ChangeAsync(string html) => HtmlChanged.InvokeAsync(html);

    [JSInvokable]
    public void ShowState(string[] commands)
    {
        active.Clear();
        active.UnionWith(commands);
        StateHasChanged();
    }

    [JSInvokable]
    public async Task CommandAsync(string command)
    {
        switch (command)
        {
            case "link":
                await AskForLinkAsync();
                StateHasChanged();
                break;
            case "tools":
                await tools.FocusAsync();
                break;
            default:
                await Command.InvokeAsync(command);
                break;
        }
    }

    [JSInvokable]
    public void ShowDrop(bool isOver)
    {
        IsBusyWithDrop = isOver;
        StateHasChanged();
    }

    [JSInvokable]
    public Task AddFilesAsync(PickedFile[] files) => FilesAdded.InvokeAsync(files);

    [JSInvokable]
    public void NoteProgress(int key, int percent) => Progressed?.Invoke(key, percent);

    [JSInvokable]
    public void EndUpload(int key, int status, string answer)
    {
        try
        {
            if (status is >= 200 and < 300)
            {
                Uploaded?.Invoke(key, JsonSerializer.Deserialize(answer, CowlookJsonContext.Default.DraftAttachment), null);
                return;
            }

            Uploaded?.Invoke(key, null, status == 0 ? null : JsonSerializer.Deserialize(answer, CowlookJsonContext.Default.Problem)?.Code);
        }
        catch (JsonException)
        {
            // A proxy has answered instead of cowlook, usually because the file is too large for it.
            Uploaded?.Invoke(key, null, status == 413 ? ProblemCodes.PayloadTooLarge : null);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        module ??= new(Script, "./Components/Common/Editor.razor.js");
        if (shownVersion != Version)
        {
            var isFirst = shownVersion is null;
            shownVersion = Version;
            reference ??= DotNetObjectReference.Create(this);
            await module.RunAsync(isFirst ? "open" : "load", frame, Html, reference);
        }
    }

    private Task ExecuteAsync(string command, string? value) => module?.RunAsync("execute", frame, command, value) ?? Task.CompletedTask;

    private async Task AskForLinkAsync() => link = module is null ? "https://" : await module.GetAsync("beginLink", "https://", frame);

    private async Task InsertLinkAsync(string address)
    {
        link = null;
        await ExecuteAsync("link", address);
    }

    private async Task CancelLinkAsync()
    {
        link = null;
        await FocusAsync();
    }

    private Task LeaveToolsAsync(KeyboardEventArgs args) => args.Key == "Escape" ? FocusAsync() : Task.CompletedTask;
}
