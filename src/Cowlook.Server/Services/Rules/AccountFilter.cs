using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>What the server keeps in memory about the filter of one account. Everything here can be read again.</summary>
internal sealed class AccountFilter(FilterProviders providers)
{
    public FilterProviders Providers { get; } = providers;

    /// <summary>Held from the question to the mail server until its answer is stored, so that no answer overtakes another.</summary>
    public SemaphoreSlim Turn { get; } = new(1, 1);

    public FilterView? Last { get; set; }

    /// <summary>When the mail server was asked last, whether it answered or not.</summary>
    public DateTimeOffset AskedAt { get; set; }

    public DateTimeOffset UsedAt { get; set; }

    /// <summary>The addresses of the mailbox, or null until somebody could tell them.</summary>
    public OwnAddresses? Addresses { get; set; }

    public string? DisplayName { get; set; }

    public DateTimeOffset AddressesReadAt { get; set; }
}
