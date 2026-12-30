namespace Cowlook.Contracts;

public sealed record AppearanceSettingsPatch(string? Theme = null, string? Accent = null, bool? LightReadingPane = null, int? MessageZoom = null);
