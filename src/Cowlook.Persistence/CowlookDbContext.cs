using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cowlook.Persistence;

/// EF Core unit-of-work boundary. Persistence operations belong to repositories.
/// This context intentionally exposes only entity sets and model configuration.
public sealed class CowlookDbContext : DbContext
{
    public CowlookDbContext(DbContextOptions<CowlookDbContext> options) : base(options) { }

    // Compatibility constructor for standalone development/test contexts. Runtime composition should use DI.
    public CowlookDbContext(TimeProvider? timeProvider = null, IConfiguration? configuration = null,
        DemoMailbox? demoMailbox = null, DbContextOptions<CowlookDbContext>? options = null)
        : this(CowlookDbContextCompatibilityExtensions.CreateOptions(options))
    {
        CowlookDbContextCompatibilityExtensions.RegisterRuntime(this, timeProvider ?? TimeProvider.System, configuration, demoMailbox);
    }

    public DbSet<PrincipalEntity> PrincipalEntities => Set<PrincipalEntity>();
    public DbSet<AccountEntity> AccountEntities => Set<AccountEntity>();
    public DbSet<FolderEntity> FolderEntities => Set<FolderEntity>();
    public DbSet<UserSettingsEntity> UserSettingsEntities => Set<UserSettingsEntity>();
    public DbSet<SessionEntity> SessionEntities => Set<SessionEntity>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
            optionsBuilder.UseInMemoryDatabase($"cowlook-{Guid.CreateVersion7():N}");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CowlookDbContext).Assembly);
}
