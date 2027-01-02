namespace Cowlook.Client.Core.Services;

/// <summary>Where the lines of a chart are. There is one in the middle, so both have to be round numbers.</summary>
public static class ChartScale
{
    /// <returns>The smallest even multiple of a power of ten that is not below the value, and at least 2.</returns>
    public static long TopFor(long highest)
    {
        for (var power = 1L; ; power *= 10)
        {
            if (highest <= power * 10)
            {
                return Math.Max((highest + (power * 2) - 1) / (power * 2), 1) * power * 2;
            }
        }
    }
}
