using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>In the order of the person. A list replaces the old one as a whole; the labels of messages do not change with it.</summary>
public sealed record CategoryList([Required, MaxItems(50), NoNulls] IReadOnlyList<Category> Items);
