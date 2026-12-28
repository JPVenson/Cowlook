using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record AddressBookChangeRequest([Required, DisplayText(100)] string Name);
