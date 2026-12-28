namespace Cowlook.Contracts;

/// <summary>Something of this type has changed. It says what to ask again, never what the change was.</summary>
/// <param name="AccountId">Null for what belongs to the person.</param>
/// <param name="State">The new token, see <see cref="StateVector"/>.</param>
/// <param name="ContainerIds">The folders or calendars concerned. Null if it could be any.</param>
/// <param name="NewMailIds">Messages that have just arrived in the inbox, for a notification.</param>
public sealed record ChangeEvent(
    Guid? AccountId, string Type, string State, IReadOnlyList<Guid>? ContainerIds = null, IReadOnlyList<Guid>? NewMailIds = null);
