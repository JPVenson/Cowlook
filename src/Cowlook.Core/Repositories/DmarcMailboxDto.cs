using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>A mailbox in which the server looks for DMARC reports.</summary>
/// <param name="LastMessage">So far the messages were looked through. Ids grow with the time a message was first seen.</param>
/// <param name="Unreadable">Messages to the address without a report anybody can read.</param>
public sealed record DmarcMailboxDto(AccountScope Account, string Address, string AfterReading, DateTimeOffset CreatedAt, DateTimeOffset? LastRunAt = null, MessageId? LastMessage = null, int Unreadable = 0);
