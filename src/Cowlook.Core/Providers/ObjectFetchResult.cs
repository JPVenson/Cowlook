namespace Cowlook.Core.Providers;

public sealed record ObjectFetchResult(IReadOnlyList<RemoteObject> Objects, IReadOnlyList<string> MissingKeys);
