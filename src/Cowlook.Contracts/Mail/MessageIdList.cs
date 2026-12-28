namespace Cowlook.Contracts;

public sealed record MessageIdList([IdList(200)] IReadOnlyList<Guid> Ids);
