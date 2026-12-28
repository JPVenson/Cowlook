using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <param name="File">The place of the file that is being sent, from 0.</param>
/// <param name="Part">What became of its entries so far. Null while nobody knows.</param>
public sealed record ImportProgress(int File, ImportResponse? Part);
