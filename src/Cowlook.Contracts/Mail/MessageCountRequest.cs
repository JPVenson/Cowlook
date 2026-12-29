using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Asks how many messages several lists have, without reading any of them.</summary>
public sealed record MessageCountRequest([Required, ItemCount(MessageCountRequest.MaxLists, 1), NoNulls] IReadOnlyList<MessageCountQuery> Lists)
{
    public const int MaxLists = 30;
}
