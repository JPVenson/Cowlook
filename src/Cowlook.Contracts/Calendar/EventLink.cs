using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A page or a file on the web that belongs to an event.</summary>
/// <param name="Address">With <c>https</c> or <c>http</c>.</param>
/// <param name="Name">What to show in place of the address.</param>
public sealed record EventLink([Required, StringLength(2048), Url] string Address, [DisplayText(255)] string? Name = null);
