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

    private static readonly (int Columns, int Rows)[] TableSizes = [(2, 2), (2, 4), (3, 3), (3, 5), (4, 4), (5, 5), (6, 4)];

    // What the script understands. The caret says which row and which column.
    private static readonly (string Name, string Label, bool StartsGroup)[] TableChanges =
    [
        ("rowAbove", "TableRowAbove", false), ("rowBelow", "TableRowBelow", false), ("columnBefore", "TableColumnBefore", true), ("columnAfter", "TableColumnAfter", false),
        ("deleteRow", "TableDeleteRow", true), ("deleteColumn", "TableDeleteColumn", false), ("deleteTable", "TableDelete", false)
    ];

    /// <summary>In pixels. The largest fits into the window of most mail programs, and wider pictures get it when they are inserted.</summary>
    private static readonly (string Name, string Label, int Width)[] PictureSizes = [("small", "PictureSmall", 160), ("medium", "PictureMedium", 320), ("large", "PictureLarge", 640)];

    private static readonly int[] PointSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36];

    private readonly HashSet<string> active = [];
    private DotNetObjectReference<Editor>? reference;
    private ScriptModule? module;

    /// <summary>Done when the page of the editor exists. A parent calls before that, because it is told first that it was rendered.</summary>
    private readonly TaskCompletionSource<ScriptModule?> opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ElementReference frame, area, tools;
    private int? shownVersion;
    private string? link;

    /// <summary>How wide the chosen picture is by itself, 0 if that is not known, or null without one.</summary>
    private int? picture;
    private string? pictureText;

    /// <summary>The text is shown as HTML in a field of its own, and nothing of it has been checked yet.</summary>
    private bool isHtml, isChecking;
    private HtmlCheck? check;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Somebody is named with an @ in the text. Without a handler nobody is suggested.</summary>
    [Parameter] public EventCallback<IReadOnlyList<MailAddress>> Mentioned { get; set; }

    private PeopleSuggestions? people;
    private (double Left, double Top) spot;

    private string MentionStyle => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"inset-block-start: {spot.Top + 4:0}px; inset-inline-start: min({spot.Left:0}px, calc(100% - 330px));");

    /// <summary>For screen readers.</summary>
    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter] public string Html { get; set; } = "";

    /// <summary>Only text can be written and pasted. The rest of the toolbar is gone.</summary>
    [Parameter] public bool IsPlainText { get; set; }

    /// <summary>Another number loads <see cref="Html"/> anew. While somebody types, the text only goes the other way.</summary>
    [Parameter] public int Version { get; set; }
    [Parameter] public EventCallback<string> HtmlChanged { get; set; }

    /// <summary><see cref="Html"/> is what somebody has written as HTML, and goes on being shown like that. Counts with a new <see cref="Version"/>.</summary>
    [Parameter] public bool ShowsHtml { get; set; }
    [Parameter] public EventCallback<bool> ShowsHtmlChanged { get; set; }

    /// <summary>The message whose pictures the text can show, or null for a text of its own.</summary>
    [Parameter] public Guid? DraftId { get; set; }

    /// <summary>For the HTML. The server has the last word.</summary>
    [Parameter] public int MaxLength { get; set; } = DraftContent.MaxHtmlLength;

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

    /// <summary>Tab goes to the next cell and makes a new row at the end, so the number of rows is only a beginning.</summary>
    private IReadOnlyList<MenuItem> Tables => IsInTable
        ? [.. TableChanges.Select(change => new MenuItem($"compose.table.{change.Name}", Text[change.Label], () => ExecuteAsync("changeTable", change.Name), change.Name.StartsWith("delete", StringComparison.Ordinal) ? "trash" : "plus", StartsGroup: change.StartsGroup))]
        : [.. TableSizes.Select(size => new MenuItem("compose.insertTable.size", Text.Format("TableSize", size.Columns, size.Rows), () => ExecuteAsync("table", $"{size.Columns}x{size.Rows}")))];

    private IReadOnlyList<MenuItem> PictureChanges =>
    [
        .. PictureSizes.Where(size => picture == 0 || size.Width < picture).Select(size => new MenuItem($"compose.picture.{size.Name}", Text.Format(size.Label, size.Width), () => ExecuteAsync("changePicture", $"width:{size.Width}"))),
        new("compose.picture.original", picture is > 0 ? Text.Format("PictureOriginal", picture) : Text["PictureOriginalUnknown"], () => ExecuteAsync("changePicture", "width:")),
        new("compose.picture.text", Text["PictureText"], AskForPictureTextAsync, "note", StartsGroup: true),
        new("compose.picture.remove", Text["PictureRemove"], () => ExecuteAsync("changePicture", "remove"), "trash")
    ];

    private string? Note => check?.Problem is { } problem ? problem == ProblemCodes.TextRefused ? Text.Problem(problem) : Text["HtmlNotChecked"]
        : check?.Removed is { Count: > 0 } removed ? Text.Format(isHtml ? "HtmlWillLose" : "HtmlHasLost", string.Join(", ", removed))
        : isHtml ? Text["HtmlHint"] : null;

    private bool IsInTable => active.Contains("table");

    private IReadOnlyList<MenuItem> Fonts => [.. Families.Select(font => new MenuItem("compose.format.font.to", Text[font.Label], () => ExecuteAsync("fontName", font.Value)))];

    private IReadOnlyList<MenuItem> Colours => [.. Palette.Select(colour => new MenuItem("compose.format.colour.to", Text[colour.Label], () => ExecuteAsync("foreColor", colour.Value), Colour: colour.Value))];

    private IReadOnlyList<MenuItem> Highlights => [.. Markers.Select(colour => new MenuItem("compose.format.highlight.to", Text[colour.Label], () => ExecuteAsync("hiliteColor", colour.Value), Colour: colour.Value))];

    public async ValueTask DisposeAsync()
    {
        people?.Dispose();
        check?.Dispose();
        opened.TrySetResult(null);
        if (module is not null)
        {
            await module.RunAsync("close", frame);
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    public Task FocusAsync() => RunAsync("focus", frame, false);

    /// <summary>The first focus of a form that has just opened. The editor may take a while to load, and whoever already writes in another field stays there.</summary>
    public Task BeginAsync() => RunAsync("focus", frame, true);

    /// <summary>The text as it stands now, including what was typed a moment ago.</summary>
    public async Task<string> ReadAsync() => module is { } ready && opened.Task.IsCompleted ? await ready.GetAsync<string?>("read", null, frame) ?? Html : Html;

    /// <summary>What the person has written, without signature and quote.</summary>
    public Task<string> ReadOwnTextAsync() => module is { } ready && opened.Task.IsCompleted ? ready.GetAsync("readOwnText", "", frame) : Task.FromResult("");

    public Task PickFilesAsync(bool isInline) => RunAsync("pick", frame, isInline);

    /// <summary>Files dropped anywhere on the element are added, and the keys of <see cref="Command"/> work in all of it.</summary>
    public Task WatchAsync(ElementReference host) => RunAsync("watch", frame, host);

    public Task UploadAsync(int key, UploadTarget target) => RunAsync("upload", frame, key, target.Address, target.Headers);

    public Task ForgetFileAsync(int key) => RunAsync("forget", key);

    public Task InsertPictureAsync(string address, string name) => RunAsync("insertPicture", frame, address, name);

    /// <summary>Puts a text where the caret is.</summary>
    /// <param name="html">Cleaned by the server when it was stored.</param>
    public Task InsertAsync(string html) => RunAsync("insert", frame, html);

    /// <summary>What the person has written with its formatting, without signature and quote.</summary>
    public Task<string> ReadOwnHtmlAsync() => module is { } ready && opened.Task.IsCompleted ? ready.GetAsync("readOwnHtml", "", frame) : Task.FromResult("");

    /// <summary>Puts another signature in the place of the old one, unless somebody has changed that.</summary>
    /// <param name="isForced">The person has chosen it, so it replaces whatever is there.</param>
    /// <returns>Whether it did not come although it is another one, because somebody has changed the old one.</returns>
    public async Task<bool> SetSignatureAsync(string? html, bool isForced) => await opened.Task is { } ready && await ready.GetAsync("setSignature", false, frame, html ?? "", isForced);

    /// <summary>Asks before the page is left while something is not stored.</summary>
    public Task GuardAsync(bool isNeeded) => RunAsync("guard", isNeeded);

    [JSInvokable]
    public async Task ChangeAsync(string html)
    {
        await HtmlChanged.InvokeAsync(html);
        if (isHtml && await check!.FollowAsync(html, DraftId))
        {
            StateHasChanged();
        }
    }

    /// <summary>For pictures the text has from the Internet. The browser must not ask there itself.</summary>
    [JSInvokable]
    public async Task<string?[]> ShowPicturesAsync(string[] addresses) => [.. await Compose.ShowPicturesAsync(addresses)];

    /// <param name="typed">What follows the @, or null if the caret is somewhere else now.</param>
    /// <param name="left">Where the @ stands, seen from the editor.</param>
    [JSInvokable]
    public async Task MentionAsync(string? typed, double left, double top)
    {
        if (!Mentioned.HasDelegate)
        {
            return;
        }

        people ??= new(Senders);
        spot = (left, top);
        if (typed is null)
        {
            people.Clear();
        }
        else
        {
            await people.FindAsync(typed, _ => false);
        }

        await RunAsync("holdKeys", frame, people.Found.Count > 0);
        StateHasChanged();
    }

    [JSInvokable]
    public async Task MentionKeyAsync(string key)
    {
        if (people is null || people.Move(key))
        {
            StateHasChanged();
            return;
        }

        if (key is "Enter" or "Tab" && people.Chosen is { } choice)
        {
            await MentionAsync(choice);
        }
        else
        {
            people.Clear();
            await RunAsync("holdKeys", frame, false);
        }

        StateHasChanged();
    }

    private async Task MentionAsync(PeopleChoice choice)
    {
        people!.Clear();
        await RunAsync("mention", frame, choice.Group?.Name ?? choice.People[0].Name ?? choice.People[0].Address, choice.Group is null ? choice.People[0].Address : null);
        await Mentioned.InvokeAsync(choice.People);
    }

    [JSInvokable]
    public void ShowState(string[] commands)
    {
        active.Clear();
        active.UnionWith(commands);
        picture = commands.FirstOrDefault(command => command.StartsWith("picture:", StringComparison.Ordinal)) is { } chosen
            ? int.Parse(chosen["picture:".Length..], System.Globalization.CultureInfo.InvariantCulture) : null;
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

    protected override void OnInitialized() => check = new(Compose, Clock);

    protected override void OnParametersSet()
    {
        if (shownVersion != Version)
        {
            isHtml = ShowsHtml && !IsPlainText;
            check!.Clear();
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
            await module.RunAsync(isFirst ? "open" : "load", frame, isHtml ? "" : Html, IsPlainText, reference);
            if (isHtml)
            {
                await module.RunAsync("openSource", frame, area, Html);
            }

            opened.TrySetResult(module);
        }
    }

    private async Task ToggleHtmlAsync()
    {
        if (await opened.Task is not { } ready)
        {
            return;
        }

        if (isHtml)
        {
            isChecking = true;
            var isDone = await LeaveHtmlAsync(ready);
            isChecking = false;
            if (!isDone)
            {
                return;
            }
        }
        else
        {
            if (!await ready.RunAsync("openSource", frame, area, null))
            {
                return;
            }

            check!.Clear();
        }

        isHtml = !isHtml;
        await ShowsHtmlChanged.InvokeAsync(isHtml);
    }

    /// <summary>What somebody has written comes back from the server before the page of the editor shows it, so what they see is what leaves.</summary>
    /// <returns>False if there was no answer. Then everything stays as it is.</returns>
    private async Task<bool> LeaveHtmlAsync(ScriptModule ready)
    {
        // One text if something was changed, and none otherwise.
        if (await ready.GetAsync<string[]?>("readSource", null, frame) is not { } written)
        {
            return false;
        }

        if (written is [])
        {
            check!.Clear();
            return await ready.RunAsync("closeSource", frame, null);
        }

        if (await check!.CleanAsync(written[0], DraftId) is not { } cleaned || !await ready.RunAsync("closeSource", frame, cleaned))
        {
            return false;
        }

        await HtmlChanged.InvokeAsync(cleaned);
        return true;
    }

    private Task ExecuteAsync(string command, string? value) => RunAsync("execute", frame, command, value);

    private async Task RunAsync(string function, params object?[] arguments)
    {
        if (await opened.Task is { } ready)
        {
            await ready.RunAsync(function, arguments);
        }
    }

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

    private async Task AskForPictureTextAsync()
    {
        pictureText = module is null ? null : await module.GetAsync<string?>("beginPictureText", null, frame);
        StateHasChanged();
    }

    private async Task DescribePictureAsync(string text)
    {
        pictureText = null;
        await ExecuteAsync("changePicture", $"alt:{text.Trim()}");
    }

    private async Task CancelPictureTextAsync()
    {
        pictureText = null;
        await FocusAsync();
    }

    private Task LeaveToolsAsync(KeyboardEventArgs args) => args.Key == "Escape" ? FocusAsync() : Task.CompletedTask;
}
