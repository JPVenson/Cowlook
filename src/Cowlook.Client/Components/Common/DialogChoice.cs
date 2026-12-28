namespace Cowlook.Client.Components.Common;

/// <summary>One choice of a <see cref="ChoiceDialog"/>.</summary>
/// <param name="Hint">For example why it is not possible.</param>
public sealed record DialogChoice(string Value, string Label, bool IsDisabled = false, string? Hint = null);
