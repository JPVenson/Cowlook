using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The mailboxes of the person: the one they sign in with, and those they have added.</summary>
public interface IAccountService
{
    event Action? Changed;

    /// <summary>The own one first, then the others in the order they were added.</summary>
    IReadOnlyList<AccountSummary> Accounts { get; }

    /// <summary>The one the person signs in with. Null until the application has started.</summary>
    AccountSummary? Own { get; }

    bool HasSeveral { get; }

    /// <summary>Accounts whose mail server knows rules, automatic replies and forwarding.</summary>
    IReadOnlyList<AccountSummary> WithRules { get; }

    /// <summary>Mail servers of which accounts can be added. Empty until <see cref="LoadServersAsync"/>, and if the operator offers none.</summary>
    IReadOnlyList<LinkableServer> Servers { get; }

    AccountSummary? Find(Guid? accountId);

    /// <summary>The name of a calendar, a list or an address book among those of all accounts. Those of the own one need no more than their name.</summary>
    string NameIn(Guid accountId, string name);

    /// <summary>Whether rules can be made for messages of an account.</summary>
    bool HasRules(Guid? accountId);

    /// <summary>Takes over what the start of the application has read.</summary>
    void Show(IReadOnlyList<AccountSummary> accounts);

    Task ReloadAsync();

    Task LoadServersAsync();

    /// <returns>Null if it worked, otherwise a code of <see cref="ProblemCodes"/>, or <c>offline</c>.</returns>
    Task<string?> LinkAsync(AccountLinkRequest request);

    /// <inheritdoc cref="LinkAsync"/>
    Task<string?> SetPasswordAsync(Guid accountId, string password);

    /// <inheritdoc cref="LinkAsync"/>
    Task<string?> UnlinkAsync(Guid accountId);
}
