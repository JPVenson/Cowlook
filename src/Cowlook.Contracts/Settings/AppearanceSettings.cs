namespace Cowlook.Contracts;

/// <param name="Accent">Name of the colour of the frame and of everything that can be clicked.</param>
/// <param name="LightReadingPane">Messages stand on white even if everything around them is dark.</param>
/// <param name="MessageZoom">Size of the text of messages in percent: 100, 115, 130 or 150.</param>
public sealed record AppearanceSettings(string Theme, string Accent = "blue", bool LightReadingPane = false, int MessageZoom = 100);
