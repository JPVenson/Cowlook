using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Messages that go along as files with one somebody is writing. They count as forwarded once it has left.</summary>
public sealed record DraftMessagesRequest([Required, MaxItems(50)] IReadOnlyList<Guid> MessageIds);
