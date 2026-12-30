using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Addresses the mail server has made up for the own mailbox and that end after some time.</summary>
public interface ITemporaryAddressService
{
    event Action? Changed;

    /// <summary>False if the operator offers none.</summary>
    bool IsOffered { get; }

    /// <summary>Null until they were read.</summary>
    IReadOnlyList<TemporaryMailAddress>? Items { get; }

    /// <summary>Why the last request was refused: a code of <see cref="ProblemCodes"/>, or empty if there was no answer. Null if it was not.</summary>
    string? Problem { get; }

    Task LoadAsync();

    /// <param name="days">Null for as long as somebody wants.</param>
    Task<bool> AddAsync(string description, int? days);

    /// <summary>Gives it another end, counted from now.</summary>
    Task<bool> ExtendAsync(string address, int? days);

    Task<bool> DeleteAsync(string address);
}
