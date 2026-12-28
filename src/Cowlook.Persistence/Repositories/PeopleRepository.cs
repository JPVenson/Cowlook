using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class PeopleRepository(CowlookDbContext database) : IPeopleRepository
{
    public async Task<IReadOnlyList<RemoteAddress>> FindAsync(PrincipalScope scope, string text, int limit, CancellationToken cancellationToken)
    {
        // A word may begin the address or any part of the name.
        var escaped = text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        var (start, inside) = ($"{escaped}%", $"% {escaped}%");
        var used = await Of(scope).Where(row => !row.IsHidden && (EF.Functions.ILike(row.Address, start, "\\")
                || EF.Functions.ILike(row.DisplayName ?? "", start, "\\") || EF.Functions.ILike(row.DisplayName ?? "", inside, "\\")))
            .OrderByDescending(row => row.UseCount).ThenByDescending(row => row.LastUsedAt).Take(limit)
            .Select(row => new { row.DisplayName, row.Address }).ToArrayAsync(cancellationToken);
        var hidden = await Of(scope).Where(row => row.IsHidden).Select(row => row.Address).ToArrayAsync(cancellationToken);
        var writers = await database.Messages.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && row.FromAddress != null
                && (EF.Functions.ILike(row.FromAddress, start, "\\")
                || EF.Functions.ILike(row.FromName ?? "", start, "\\") || EF.Functions.ILike(row.FromName ?? "", inside, "\\")))
            .GroupBy(row => row.FromAddress!).OrderByDescending(group => group.Count()).Take(limit + hidden.Length)
            .Select(group => new { DisplayName = group.Max(row => row.FromName), Address = group.Key }).ToArrayAsync(cancellationToken);
        return [.. used.Concat(writers).DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase)
            .Where(person => !hidden.Contains(person.Address, StringComparer.OrdinalIgnoreCase)).Take(limit).Select(person => new RemoteAddress(person.DisplayName, person.Address))];
    }

    public async Task NoteUsedAsync(PrincipalScope scope, IReadOnlyList<RemoteAddress> people, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var distinct = people.DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase).ToDictionary(person => person.Address.ToLowerInvariant());
        var addresses = distinct.Keys.ToArray();
        var known = await Of(scope).Where(row => addresses.Contains(row.Address)).AsTracking().ToDictionaryAsync(row => row.Address, cancellationToken);
        foreach (var (address, person) in distinct)
        {
            if (!known.TryGetValue(address, out var row))
            {
                database.People.Add(row = new() { PrincipalId = scope.PrincipalId.Value, Address = address, LastUsedAt = now });
            }

            (row.DisplayName, row.LastUsedAt, row.IsHidden) = (person.Name ?? row.DisplayName, now, false);
            row.UseCount++;
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task ForgetAsync(PrincipalScope scope, string address, CancellationToken cancellationToken)
    {
        address = address.ToLowerInvariant();
        if (await Of(scope).Where(row => row.Address == address).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsHidden, true), cancellationToken) == 0)
        {
            database.People.Add(new() { PrincipalId = scope.PrincipalId.Value, Address = address, LastUsedAt = DateTimeOffset.UnixEpoch, IsHidden = true });
            await database.SaveChangesAsync(cancellationToken);
        }
    }

    private IQueryable<PersonEntity> Of(PrincipalScope scope) => database.People.Where(row => row.PrincipalId == scope.PrincipalId.Value);
}
