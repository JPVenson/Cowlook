namespace Cowlook.Rendering.Text;

/// <param name="Depth">How often the line was quoted.</param>
internal readonly record struct TextLine(int Depth, string Text);
