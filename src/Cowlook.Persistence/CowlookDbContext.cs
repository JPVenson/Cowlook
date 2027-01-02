using Cowlook.Core.Identifiers;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence;

/// <summary>
/// The tables and nothing else. Queries and commands belong to the repositories, table definitions to the classes
/// in <c>Configurations</c>. Only the owner filters are here, because EF Core reads their value from the context.
/// </summary>
internal sealed class CowlookDbContext(DbContextOptions<CowlookDbContext> options, DataScope scope) : DbContext(options)
{
    public DbSet<PrincipalEntity> Principals => Set<PrincipalEntity>();
    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();
    public DbSet<ChangeScopeEntity> ChangeScopes => Set<ChangeScopeEntity>();
    public DbSet<UserSettingsEntity> UserSettings => Set<UserSettingsEntity>();
    public DbSet<ContainerEntity> Containers => Set<ContainerEntity>();
    public DbSet<FolderEntity> Folders => Set<FolderEntity>();
    public DbSet<SessionEntity> Sessions => Set<SessionEntity>();
    public DbSet<PushTargetEntity> PushTargets => Set<PushTargetEntity>();

    public DbSet<MessageEntity> Messages => Set<MessageEntity>();
    public DbSet<MessageDetailEntity> MessageDetails => Set<MessageDetailEntity>();
    public DbSet<ThreadRefEntity> ThreadRefs => Set<ThreadRefEntity>();
    public DbSet<TrustedSenderEntity> TrustedSenders => Set<TrustedSenderEntity>();
    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();
    public DbSet<CalendarPublicationEntity> CalendarPublications => Set<CalendarPublicationEntity>();
    public DbSet<SnoozeEntity> Snoozes => Set<SnoozeEntity>();
    public DbSet<CleanUpEntity> CleanUps => Set<CleanUpEntity>();
    public DbSet<DmarcMailboxEntity> DmarcMailboxes => Set<DmarcMailboxEntity>();
    public DbSet<DmarcReportEntity> DmarcReports => Set<DmarcReportEntity>();
    public DbSet<DraftEntity> Drafts => Set<DraftEntity>();
    public DbSet<DraftAttachmentEntity> DraftAttachments => Set<DraftAttachmentEntity>();
    public DbSet<SendOperationEntity> SendOperations => Set<SendOperationEntity>();
    public DbSet<IdentityEntity> Identities => Set<IdentityEntity>();
    public DbSet<SignatureEntity> Signatures => Set<SignatureEntity>();
    public DbSet<PersonEntity> People => Set<PersonEntity>();
    public DbSet<KeyEntity> Keys => Set<KeyEntity>();
    public DbSet<SignaturePictureEntity> SignaturePictures => Set<SignaturePictureEntity>();
    public DbSet<RuleVersionEntity> RuleVersions => Set<RuleVersionEntity>();

    public DbSet<PendingAuthorizationEntity> PendingAuthorizations => Set<PendingAuthorizationEntity>();
    public DbSet<AppPasswordEntity> AppPasswords => Set<AppPasswordEntity>();
    public DbSet<AccountCredentialEntity> AccountCredentials => Set<AccountCredentialEntity>();
    public DbSet<AuditEventEntity> AuditEvents => Set<AuditEventEntity>();

    public DbSet<GroupwareAccountEntity> GroupwareAccounts => Set<GroupwareAccountEntity>();
    public DbSet<CalendarEntity> Calendars => Set<CalendarEntity>();
    public DbSet<CalendarPreferenceEntity> CalendarPreferences => Set<CalendarPreferenceEntity>();
    public DbSet<CalendarSourceEntity> CalendarSources => Set<CalendarSourceEntity>();
    public DbSet<CalendarObjectEntity> CalendarObjects => Set<CalendarObjectEntity>();
    public DbSet<CalendarItemEntity> CalendarItems => Set<CalendarItemEntity>();
    public DbSet<CalendarOccurrenceEntity> CalendarOccurrences => Set<CalendarOccurrenceEntity>();
    public DbSet<TaskPreferenceEntity> TaskPreferences => Set<TaskPreferenceEntity>();
    public DbSet<AttendeeReplyEntity> AttendeeReplies => Set<AttendeeReplyEntity>();
    public DbSet<ReminderStateEntity> ReminderStates => Set<ReminderStateEntity>();
    public DbSet<AddressBookEntity> AddressBooks => Set<AddressBookEntity>();
    public DbSet<ContactEntity> Contacts => Set<ContactEntity>();

    // The all-zero id owns nothing, so an unbound scope sees no rows.
    private Guid Owner => scope.PrincipalId.Value;
    private Guid? OnlyAccount => scope.AccountId?.Value;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CowlookDbContext).Assembly);

        modelBuilder.Entity<PrincipalEntity>().HasQueryFilter(row => row.Id == Owner);
        modelBuilder.Entity<AccountEntity>().HasQueryFilter(row =>
            row.PrincipalId == Owner && (OnlyAccount == null || row.Id == OnlyAccount));
        modelBuilder.Entity<ChangeScopeEntity>().HasQueryFilter(row =>
            row.PrincipalId == Owner && (OnlyAccount == null || row.AccountId == null || row.AccountId == OnlyAccount));
        modelBuilder.Entity<UserSettingsEntity>().HasQueryFilter(row => row.PrincipalId == Owner);
        modelBuilder.Entity<TrustedSenderEntity>().HasQueryFilter(row => row.PrincipalId == Owner);
        modelBuilder.Entity<SessionEntity>().HasQueryFilter(row => row.PrincipalId == Owner);
        modelBuilder.Entity<PushTargetEntity>().HasQueryFilter(row => row.PrincipalId == Owner);
        modelBuilder.Entity<KeyEntity>().HasQueryFilter(row => row.PrincipalId == Owner);
        modelBuilder.Entity<SignaturePictureEntity>().HasQueryFilter(row => row.PrincipalId == Owner);

        // Tables of an account reach their owner through the account, whose own filter applies there as well.
        modelBuilder.Entity<ContainerEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<MessageEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<MessageDetailEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<ThreadRefEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<DraftEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<DraftAttachmentEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<SendOperationEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<IdentityEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<SignatureEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CategoryEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarPublicationEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<SnoozeEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CleanUpEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<PersonEntity>().HasQueryFilter(row => row.PrincipalId == Owner);
        modelBuilder.Entity<AppPasswordEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<AccountCredentialEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<RuleVersionEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<FolderEntity>().HasQueryFilter(row => row.Container!.Account!.PrincipalId == Owner);
        modelBuilder.Entity<GroupwareAccountEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarPreferenceEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarSourceEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarObjectEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarItemEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<CalendarOccurrenceEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<TaskPreferenceEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<AttendeeReplyEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<ReminderStateEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<AddressBookEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<ContactEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<DmarcMailboxEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<DmarcReportEntity>().HasQueryFilter(row => row.Account!.PrincipalId == Owner);
        modelBuilder.Entity<DmarcRowEntity>().HasQueryFilter(row => row.Report!.Account!.PrincipalId == Owner);
    }
}
