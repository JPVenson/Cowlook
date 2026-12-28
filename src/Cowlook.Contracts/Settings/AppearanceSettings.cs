namespace Cowlook.Contracts;

/// <param name="Accent">Name of the colour of the frame and of everything that can be clicked.</param>
public sealed record AppearanceSettings(string Theme, string Accent = "blue");
