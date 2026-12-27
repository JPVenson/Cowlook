namespace Cowlook.Contracts;

public sealed record SettingsDocument(
    int SchemaVersion,
    string Etag,
    ViewSettings Values,
    IReadOnlyList<string> ExplicitKeys);
