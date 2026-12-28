using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Messages on their way out, and those a person has to decide about.</summary>
public interface IOutboxService
{
    event Action? Changed;

    /// <summary>What has not left, and what has left without a copy. The latest first.</summary>
    IReadOnlyList<OutboxItem> Open { get; }

    /// <summary>What to tell about in a notice right now.</summary>
    IReadOnlyList<OutboxItem> Notices { get; }

    Task LoadAsync();

    void Track(OutboxItem item);

    /// <summary>Tells about the message of a draft as if it had been sent here, because it goes on in a window that closes when it is sent.</summary>
    void Expect(Guid draftId);

    void Dismiss(Guid id);

    /// <summary>Stops a message that has not begun to leave.</summary>
    /// <returns>The draft to go on with, or null if it is too late.</returns>
    Task<Guid?> CancelAsync(Guid id);

    Task ResolveAsync(Guid id, string decision);

    /// <param name="sendAt">When the message leaves instead, or null for now.</param>
    Task RescheduleAsync(Guid id, DateTimeOffset? sendAt);

    /// <summary>Tries once more to store the copy of a message that has left.</summary>
    /// <returns>False if the mail server does not take it.</returns>
    Task<bool> StoreSentCopyAsync(Guid id);

    /// <summary>Where the browser gets the message as it left. Only if it <see cref="OutboxItem.HasMessage"/>.</summary>
    string GetMessageAddress(Guid id);

    /// <summary>
    /// The recipients the mail server does not take, if others would be left without them. Nobody has received anything then, because a
    /// message goes to everybody or to nobody.
    /// </summary>
    IReadOnlyList<string> FindRefused(OutboxItem item);

    /// <summary>Takes the refused recipients out of the draft and sends it to the others.</summary>
    /// <returns>False if it could not be sent. The draft has everything that was typed.</returns>
    Task<bool> SendWithoutRefusedAsync(OutboxItem item, int undoSeconds);
}
