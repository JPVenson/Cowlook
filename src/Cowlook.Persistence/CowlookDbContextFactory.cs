using Cowlook.Core.Identifiers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Cowlook.Persistence;

/// <summary>Lets <c>dotnet ef migrations add</c> read the model without starting the server or a database.</summary>
internal sealed class CowlookDbContextFactory : IDesignTimeDbContextFactory<CowlookDbContext>
{
    public CowlookDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<CowlookDbContext>().UseNpgsql("Host=design-time-only").Options, new DataScope());
}
