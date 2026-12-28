namespace Cowlook.Core.Calendar;

/// <param name="Original">The old series, which now ends before the chosen occurrence.</param>
/// <param name="Following">The new series, which starts with it. It is stored first (architecture/09, 8.7).</param>
public sealed record SplitSeriesResult(string Original, string Following);
