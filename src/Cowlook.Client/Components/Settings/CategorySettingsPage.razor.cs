using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class CategorySettingsPage : IDisposable
{
    private string newName = "";
    private string newColour = "#038387";

    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose()
    {
        Categories.Changed -= Refresh;
        Settings.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Categories.Changed += Refresh;
        Settings.Changed += Refresh;
    }

    private bool IsFavourite(Category category) => Settings.FavouriteCategories.Contains(category.Keyword);

    private Task RenameAsync(Category category, string? name) =>
        string.IsNullOrWhiteSpace(name) || name == Text.CategoryName(category) ? Task.CompletedTask : ChangeAsync(category, category with { Name = name.Trim() });

    private Task<bool> ChangeAsync(Category old, Category changed) => Categories.ReplaceAsync([.. Categories.Items.Select(category => category.Keyword == old.Keyword ? changed : category)]);

    private async Task DeleteAsync(Category category)
    {
        if (await Shell.ConfirmAsync(Text.Format("DeleteCategoryQuestion", Text.CategoryName(category)), Text["DeleteCategoryHint"], Text["Delete"])
            && await Categories.ReplaceAsync([.. Categories.Items.Where(other => other.Keyword != category.Keyword)]) && IsFavourite(category))
        {
            // A new one with the same name would have the same keyword, and be a favourite nobody has asked for.
            await Settings.ToggleFavouriteCategoryAsync(category.Keyword);
        }
    }

    private async Task AddAsync()
    {
        if (!string.IsNullOrWhiteSpace(newName) && await Categories.AddAsync(newName, newColour))
        {
            newName = "";
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
