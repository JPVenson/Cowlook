using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Components.Common;

/// <summary>Who fits what is typed into a field for addresses, and which of them Enter takes (specs/ui-03, section 6).</summary>
public sealed class PeopleSuggestions(ISenderService senders) : IDisposable
{
    private const int MostPeople = 6;
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(120);

    private CancellationTokenSource? search;

    public IReadOnlyList<PeopleChoice> Found { get; private set; } = [];

    /// <summary>-1 if somebody has typed an address of their own.</summary>
    public int Highlighted { get; private set; }

    public PeopleChoice? Chosen => Found.Count > 0 && Highlighted >= 0 ? Found[Highlighted] : null;

    /// <param name="isPresent">Whoever is in the field already is not suggested.</param>
    public async Task FindAsync(string typed, Func<MailAddress, bool> isPresent)
    {
        Stop();
        search = new();
        var token = search.Token;
        var wanted = typed.Trim();
        if (wanted.Length == 0)
        {
            Found = [];
            return;
        }

        await Task.Delay(TypingPause, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (token.IsCancellationRequested)
        {
            return;
        }

        var people = await senders.FindPeopleAsync(wanted, token);
        if (!token.IsCancellationRequested)
        {
            // A list is taken as its members. Those who are there already stay as they are.
            Found =
            [
                .. people.Groups.Where(group => !group.Members.All(isPresent)).Select(group => new PeopleChoice(group.Members, group)),
                .. people.Items.Where(person => !isPresent(person)).Take(MostPeople).Select(person => new PeopleChoice([person]))
            ];

            // Somebody who types a whole address means exactly that one.
            Highlighted = RecipientParser.IsAddress(wanted) && Found.All(choice => !choice.People[0].Address.Equals(wanted, StringComparison.OrdinalIgnoreCase)) ? -1 : 0;
        }
    }

    /// <summary>Up and down.</summary>
    /// <returns>Whether the key meant the list.</returns>
    public bool Move(string key)
    {
        if (Found.Count == 0 || key is not ("ArrowDown" or "ArrowUp"))
        {
            return false;
        }

        Highlighted = key == "ArrowDown" ? (Highlighted + 1) % Found.Count : Highlighted <= 0 ? Found.Count - 1 : Highlighted - 1;
        return true;
    }

    public void Clear()
    {
        Stop();
        Found = [];
    }

    /// <summary>Never suggests somebody again. A person who is written to once more comes back.</summary>
    public Task ForgetAsync(PeopleChoice choice)
    {
        Found = [.. Found.Where(other => other != choice)];
        return senders.ForgetPersonAsync(choice.People[0].Address);
    }

    public void Dispose() => Stop();

    private void Stop()
    {
        search?.Cancel();
        search?.Dispose();
        search = null;
    }
}
