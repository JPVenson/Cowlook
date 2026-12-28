namespace Cowlook.Persistence.Entities;

/// <summary>cache.thread_ref: the conversation of every id that messages mention, also of messages not seen yet.</summary>
internal sealed class ThreadRefEntity
{
    public required Guid AccountId { get; init; }
    public required Guid RefKey { get; init; }
    public required Guid ThreadId { get; set; }
    public AccountEntity? Account { get; init; }
}
