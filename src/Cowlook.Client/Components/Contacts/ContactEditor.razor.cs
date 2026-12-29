using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Contacts;

/// <summary>The form for a new contact and for one that is changed.</summary>
public sealed partial class ContactEditor : IAsyncDisposable
{
    /// <summary>In the list of uses: the name another program gave an entry, as long as nobody chooses another.</summary>
    private const string OwnLabel = "label";

    private static readonly string[] Uses = ["work", "home", "other"];
    private static readonly string[] Kinds = ["voice", "mobile", "fax", "pager"];

    private bool showsNames, isRefused, hasBadPhoto;
    private ScriptModule? module;
    private ElementReference editor, first;
    private DotNetObjectReference<ContactEditor>? reference;
    private RecipientField? members;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public ContactForm Form { get; set; } = default!;
    [Parameter] public bool IsNew { get; set; }

    /// <summary>The contact as it is stored, for its picture.</summary>
    [Parameter] public ContactSummary? Stored { get; set; }

    /// <summary>The books a new contact can go to.</summary>
    [Parameter] public IReadOnlyList<AddressBookSummary> Books { get; set; } = [];
    [Parameter] public Guid? BookId { get; set; }
    [Parameter] public EventCallback<Guid> BookChosen { get; set; }

    /// <summary>Why the last attempt was refused.</summary>
    [Parameter] public string? Problem { get; set; }
    [Parameter] public EventCallback Saved { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Somebody wants to store this version although another one was stored meanwhile.</summary>
    [Parameter] public EventCallback KeepMine { get; set; }

    /// <summary>Or gives way to the other one.</summary>
    [Parameter] public EventCallback OtherTaken { get; set; }

    private string Title => Form.IsList ? IsNew ? "Person.NewList" : "Person.EditList" : IsNew ? "Person.New" : "Person.EditTitle";

    private string Called => string.Join(' ', new[] { Form.Given, Form.Family }.Where(part => part.Length > 0)) is { Length: > 0 } name ? name : Form.Company;

    private bool HasPhoto => Form.Photo is not null || (Stored is { HasPhoto: true } && !Form.RemovesPhoto);

    private bool HasWrongMember => Form.Members.Any(member => !RecipientParser.IsAddress(member.Address));

    private bool IsConflict => Problem == ProblemCodes.StateMismatch;

    public ValueTask DisposeAsync()
    {
        reference?.Dispose();
        return module?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    protected override void OnInitialized()
    {
        // Whoever has only a display name, a company for example, has to find it.
        showsNames = Form is { Prefix.Length: > 0 } or { Additional.Length: > 0 } or { Suffix.Length: > 0 } || (!IsNew && Form is { Given.Length: 0, Family.Length: 0 });
        if (Form.IsList)
        {
            return;
        }

        if (IsNew && Form.Emails.Count == 0)
        {
            Form.Emails.Add(new());
        }

        if (IsNew && Form.Phones.Count == 0)
        {
            Form.Phones.Add(new() { Kind = "mobile" });
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await first.FocusAsync();
            if (!Form.IsList)
            {
                reference = DotNetObjectReference.Create(this);
                await Module.RunAsync("watch", editor, reference);
            }
        }
    }

    private ScriptModule Module => module ??= new(Script, "./Components/Contacts/ContactEditor.razor.js");

    /// <summary>The browser makes a small square of it, so that no phone has to carry a photo of several megabytes.</summary>
    private async Task ChoosePhotoAsync() => TakePhoto(await Module.GetAsync<string?>("choose", ""));

    /// <param name="photo">In base64, or empty if the browser cannot read it. Null if nobody has chosen one.</param>
    [JSInvokable]
    public void TakePhoto(string? photo)
    {
        hasBadPhoto = photo is "";
        if (photo is { Length: > 0 })
        {
            Form.Photo = Convert.FromBase64String(photo);
        }

        StateHasChanged();
    }

    private static string UseOf(ContactFormLine line) => line.Label is null ? line.Use : OwnLabel;

    /// <summary>Only what the form can say for sure. The server checks the rest.</summary>
    private static bool IsInvalid(ContactFormLine line)
    {
        var text = line.Text.Trim();
        var at = text.IndexOf('@', StringComparison.Ordinal);
        return text.Length > 0 && (at <= 0 || at == text.Length - 1 || text.Contains(' ', StringComparison.Ordinal));
    }

    private static bool IsWrongPage(ContactFormLine line) => !string.IsNullOrWhiteSpace(line.Text) && ContactForm.ToWebAddress(line) is null;

    private static void SetUse(ContactFormLine line, ChangeEventArgs args)
    {
        if (args.Value is string use && use != OwnLabel)
        {
            (line.Use, line.Label) = (use, null);
        }
    }

    private static void SetUse(ContactFormAddress address, ChangeEventArgs args)
    {
        if (args.Value is string use && use != OwnLabel)
        {
            (address.Use, address.Label) = (use, null);
        }
    }

    private RenderFragment UseOptions(string? ownLabel) => builder =>
    {
        foreach (var (key, label) in Uses.Select(use => (use, Text[$"Person.Use.{use}"])).Concat(ownLabel is { } own ? [(OwnLabel, own)] : []))
        {
            builder.OpenElement(0, "option");
            builder.SetKey(key);
            builder.AddAttribute(1, "value", key);
            builder.AddContent(2, label);
            builder.CloseElement();
        }
    };

    private async Task SaveAsync()
    {
        // The last address may still be typed and not be a chip yet.
        await (members?.CommitAsync() ?? Task.CompletedTask);
        isRefused = !Form.HasName || !Form.IsBirthdayValid || HasWrongMember;
        if (!isRefused && !Form.Emails.Any(IsInvalid) && !Form.WebAddresses.Any(IsWrongPage))
        {
            await Saved.InvokeAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
