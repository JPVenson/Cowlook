namespace Cowlook.Providers.Sieve.Script;

/// <param name="Model">Null when there is no readable model block.</param>
/// <param name="IsGenuine">The code is what cowlook generated from the model. Only then does the model say what the script does.</param>
internal sealed record ReadScript(ScriptModel? Model, bool IsGenuine);
