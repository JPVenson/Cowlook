using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>The part of the form for what belongs to an event: where to meet online, categories, links and files.</summary>
public sealed partial class EventExtras
{
    private const int MostLinks = 20;

    private bool isAdding, focuses, keepsKey;
    private string address = "", name = "";
    private ElementReference addressInput;

    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventEdit Edit { get; set; } = default!;

    /// <summary>Whether the calendar keeps links.</summary>
    [Parameter] public bool CanLink { get; set; }

    /// <summary>Something has changed, which another part of the form shows: the place, or whether there is anything to save.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    private bool HasMeetings => MeetingAddress.Create(Settings.Calendar.MeetingUrl, Session.Ui.MeetingUrl) is not null;

    /// <summary>What was typed, if it is an address of the web.</summary>
    private string? Address => Uri.TryCreate(address.Contains("://", StringComparison.Ordinal) ? address.Trim() : $"https://{address.Trim()}", UriKind.Absolute, out var typed)
        && typed.Scheme is "https" or "http" && typed.Host.Contains('.', StringComparison.Ordinal) ? typed.AbsoluteUri : null;

    /// <summary>Those the person has for messages, and what is at the event from elsewhere.</summary>
    private IReadOnlyList<MenuItem> CategoryItems => [.. Categories.Items.Select(category => (Name: Text.CategoryName(category), Colour: (string?)category.Color))
        .Concat(Edit.Categories.Where(name => Text.FindCategory(Categories, name) is null).Select(name => (Name: name, Colour: (string?)null)))
        .Select(entry => new MenuItem($"calendar.category.{entry.Name}", entry.Name, () => Toggle(entry.Name), IsChecked: Has(entry.Name), Colour: entry.Colour))];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focuses)
        {
            focuses = false;
            await addressInput.FocusAsync();
        }
    }

    private bool Has(string category) => Edit.Categories.Contains(category, StringComparer.OrdinalIgnoreCase);

    private Task Toggle(string category)
    {
        Edit.Categories = Has(category) ? [.. Edit.Categories.Where(other => !other.Equals(category, StringComparison.OrdinalIgnoreCase))] : [.. Edit.Categories, category];
        return Changed.InvokeAsync();
    }

    private Task AddMeeting()
    {
        Edit.SetMeeting(MeetingAddress.Create(Settings.Calendar.MeetingUrl, Session.Ui.MeetingUrl));
        return Changed.InvokeAsync();
    }

    private Task RemoveMeeting()
    {
        Edit.SetMeeting(null);
        return Changed.InvokeAsync();
    }

    private void BeginLink() => (isAdding, focuses, address, name) = (Edit.Links.Count < MostLinks, true, "", "");

    private Task RemoveLink(EventLink link)
    {
        Edit.Links = [.. Edit.Links.Where(other => other != link)];
        return Changed.InvokeAsync();
    }

    private Task AddLink()
    {
        if (Address is { } link)
        {
            Edit.Links = [.. Edit.Links.Where(other => other.Address != link), new EventLink(link, string.IsNullOrWhiteSpace(name) ? null : name.Trim())];
            isAdding = false;
        }

        return Changed.InvokeAsync();
    }

    /// <summary>Enter adds the link and does not save the event, Escape ends the typing and does not close the form.</summary>
    private Task HandleKey(KeyboardEventArgs args)
    {
        keepsKey = args.Key is "Enter" or "Escape";
        if (args.Key == "Enter")
        {
            return AddLink();
        }

        isAdding &= args.Key != "Escape";
        return Task.CompletedTask;
    }
}
