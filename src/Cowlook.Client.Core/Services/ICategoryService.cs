using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The coloured labels of the person.</summary>
public interface ICategoryService
{
    event Action? Changed;

    IReadOnlyList<Category> Items { get; }

    bool HasWriteError { get; }

    Task LoadAsync();

    Category? Find(string keyword);

    /// <returns>Whether it was saved.</returns>
    Task<bool> ReplaceAsync(IReadOnlyList<Category> categories);

    /// <summary>Adds a label with a keyword of its own.</summary>
    Task<bool> AddAsync(string name, string color);
}
