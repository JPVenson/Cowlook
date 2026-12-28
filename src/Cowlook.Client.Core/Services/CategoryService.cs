using System.Text;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class CategoryService : ICategoryService
{
    private const int MaxKeyword = 40;

    private readonly IMailRepository _repository;
    private readonly ClientSession _session;

    public CategoryService(IMailRepository repository, ClientSession session)
    {
        (_repository, _session) = (repository, session);
        session.Ended += () => Items = [];
    }

    public event Action? Changed;

    public IReadOnlyList<Category> Items { get; private set; } = [];
    public bool HasWriteError { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            Items = await _repository.ListCategoriesAsync(_session.Lifetime);
            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // Mail works without labels. The next start asks again.
            _session.EndIfRefused(exception);
        }
    }

    public Category? Find(string keyword) => Items.FirstOrDefault(category => category.Keyword == keyword);

    public async Task<bool> ReplaceAsync(IReadOnlyList<Category> categories)
    {
        HasWriteError = false;
        try
        {
            Items = await _repository.ReplaceCategoriesAsync(categories, _session.Lifetime);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasWriteError = true;
            _session.EndIfRefused(exception);
            return false;
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    public Task<bool> AddAsync(string name, string color)
    {
        // Other programs show the keyword as it is, so it should say what the label means.
        var word = new StringBuilder();
        foreach (var sign in name.Trim().ToLowerInvariant().Replace("ß", "ss", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
        {
            if (sign is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                word.Append(sign);
            }
            else if ((char.IsWhiteSpace(sign) || sign is '-' or '_') && word is [.., not '-'])
            {
                word.Append('-');
            }
        }

        var stem = word.ToString().Trim('-') is { Length: > 0 } usable ? usable[..Math.Min(usable.Length, MaxKeyword - 4)] : "label";
        var keyword = Enumerable.Range(1, Items.Count + 1).Select(number => number == 1 ? stem : $"{stem}-{number}").First(candidate => Find(candidate) is null);
        return ReplaceAsync([.. Items, new(keyword, name.Trim(), color)]);
    }
}
