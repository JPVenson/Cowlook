namespace Cowlook.Contracts;

public sealed record ActionSettingsPatch(IReadOnlyList<string>? Row = null, IReadOnlyList<string>? Bar = null, IReadOnlyList<string>? Message = null,
    string? SwipeLeft = null, string? SwipeRight = null);
