using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Sogo;

/// <summary>Makes the folders somebody's filters in SOGo would make with the first message for them.</summary>
internal sealed class SogoFolders(IFolderRepository folders, IFolderCommandService commands)
{
    public const int MostForOneFilter = 20;

    /// <param name="paths">With a slash between a folder and the one in it.</param>
    public async Task CreateAsync(PrincipalScope scope, AccountDto account, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        var known = (await folders.ListAsync(scope, [account.Id], cancellationToken)).ToDictionary(folder => folder.Path, folder => folder.Id.Value, StringComparer.Ordinal);
        foreach (var path in paths)
        {
            Guid? parent = null;
            var place = "";
            foreach (var name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                place = place.Length == 0 ? name : $"{place}/{name}";
                if (!known.TryGetValue(place, out var id))
                {
                    known[place] = id = (await commands.CreateAsync(scope, new(account.Id.Value, parent, name), cancellationToken)).Id;
                }

                parent = id;
            }
        }
    }
}
