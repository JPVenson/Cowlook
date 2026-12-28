using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Html">Already sanitised.</param>
public sealed record SignatureDto(Guid Id, AccountId AccountId, string Name, string Html, bool IsTemplate = false);
