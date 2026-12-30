using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="AddressBookIds">Null for all.</param>
/// <param name="Text">Words that all have to be somewhere in names, addresses, numbers, organisation or notes. Accents and case do not matter.</param>
/// <param name="Kind"><c>person</c>, <c>organization</c> or <c>list</c>. Null for all.</param>
/// <param name="Order">Which name the list, and with it its letters, goes by.</param>
/// <param name="Addresses">Only contacts with one of these mail addresses. Null for all.</param>
public sealed record ContactQuery(
    [IdList(200)] IReadOnlyList<Guid>? AddressBookIds = null,
    [StringLength(200)] string? Text = null,
    [AllowedValues("person", "organization", "list", null)] string? Kind = null,
    [Range(0, int.MaxValue)] int Position = 0,
    [Range(1, 500)] int Limit = 100,
    [MaxItems(FavouritePerson.MaxCount)] IReadOnlyList<string>? Addresses = null,
    [AllowedValues("lastName", "firstName")] string Order = "lastName");
