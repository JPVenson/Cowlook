namespace Cowlook.Client.Core.Services;

/// <summary>The pictures of the people in the address books, for wherever somebody appears by their address.</summary>
public interface IPhotoService
{
    event Action? Changed;

    Task LoadAsync();

    /// <returns>Where the browser gets the picture, or null if there is none.</returns>
    string? Find(string address);

    static string AddressOf(Guid contactId, string etag) => $"/{Contracts.Routes.ApiPrefix}/{Contracts.Routes.Contacts}/{contactId}/photo?v={Uri.EscapeDataString(etag)}";
}
