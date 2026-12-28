using System.Globalization;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class StateService(IChangeScopeRepository changes) : IStateService
{
    private static readonly string[] PrincipalTypes = [StateTypes.Account, StateTypes.Settings];
    private static readonly string[] AccountTypes =
    [
        StateTypes.Folder, StateTypes.Message, StateTypes.Draft, StateTypes.Outbox, StateTypes.Identity, StateTypes.Category, StateTypes.Rules, StateTypes.MailboxSettings,
        StateTypes.Calendar, StateTypes.Event, StateTypes.Task, StateTypes.Reminder, StateTypes.AddressBook, StateTypes.Contact
    ];

    public async Task<StateVector> GetAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var scopes = await changes.ListAsync(scope, cancellationToken);
        return new(
            ToTokens(scopes.Single(entry => entry.AccountId is null), PrincipalTypes),
            scopes.Where(entry => entry.AccountId is not null)
                .ToDictionary<ChangeScopeDto, Guid, IReadOnlyDictionary<string, string>>(
                    entry => entry.AccountId!.Value.Value, entry => ToTokens(entry, AccountTypes)));
    }

    /// <summary>The generation keeps a token from before a purge from ever matching again.</summary>
    private static Dictionary<string, string> ToTokens(ChangeScopeDto scope, string[] types) => types.ToDictionary(
        type => type,
        type => string.Create(CultureInfo.InvariantCulture, $"{scope.Generation}.{scope.Changed.GetValueOrDefault(type)}"),
        StringComparer.Ordinal);
}
