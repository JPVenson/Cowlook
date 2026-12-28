using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="By">One of <c>receivedAt</c>, <c>from</c>, <c>subject</c>, <c>size</c>, <c>importance</c>.</param>
public sealed record MessageSort(
    [AllowedValues("receivedAt", "from", "subject", "size", "importance")] string By = "receivedAt",
    bool Descending = true,
    bool PinnedFirst = true);
