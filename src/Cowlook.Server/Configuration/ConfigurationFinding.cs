namespace Cowlook.Server.Configuration;

/// <summary>A configuration error. The message starts with its CFG code and never repeats the faulty value.</summary>
internal sealed class ConfigurationFinding(string message) : Exception(message);
