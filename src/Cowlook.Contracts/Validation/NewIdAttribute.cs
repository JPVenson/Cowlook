using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>
/// An id a client has made with <c>Guid.CreateVersion7()</c>. It becomes a part of the name at the calendar server, where cowlook
/// recognises its own ids by their version.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NewIdAttribute() : ValidationAttribute("The id must be a UUID of version 7.")
{
    public override bool IsValid(object? value) => value is null or Guid { Version: 7 };
}
