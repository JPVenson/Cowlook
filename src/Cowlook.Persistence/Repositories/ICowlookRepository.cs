using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cowlook.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cowlook.Persistence.Repositories;

public interface ICowlookRepository : IAccountAuthorizer
{
    PrincipalDto GetPrincipal(PrincipalScope scope);
    IReadOnlyList<AccountDto> GetAccounts(PrincipalScope scope);
    IReadOnlyList<FolderDto> GetFolders(PrincipalScope scope);
    SettingsDto GetSettings(PrincipalScope scope);
    (bool Matched, SettingsDto Current) UpdateSettings(PrincipalScope scope, SettingsPatch patch,
        IReadOnlyCollection<string>? ifMatch = null);
    void RefreshDemoFolders(PrincipalScope scope);
    SessionDto? FindSession(string secret);
    SessionCreationDto CreateSession(Guid principalId, bool sharedComputer = false);
    Guid EnsureDevelopmentPrincipal(string name = "development");
    void EndSession(SessionDto session);
    void EndSessionsForPrincipal(PrincipalScope scope);
}

/// Repository owns all EF queries, commands and entity-to-DTO mapping.
public sealed class CowlookRepository(
    CowlookDbContext database,
    TimeProvider clock,
    IConfiguration? configuration = null,
    DemoMailbox? demoMailbox = null) : ICowlookRepository
{
    private const int MaxSessions = 20;
    private static readonly object Gate = new();
    private readonly SessionOptions _limits = SessionOptions.Read(configuration);
    private readonly DemoMailbox _demoMailbox = demoMailbox ?? new(clock);

    public Guid EnsureDevelopmentPrincipal(string name = "development")
    {
        lock (Gate)
        {
            var existing = database.PrincipalEntities.SingleOrDefault(row => row.Name == name);
            if (existing is not null) return existing.Id;

            var principalId = Guid.CreateVersion7();
            var accountId = Guid.CreateVersion7();
            var principal = new PrincipalEntity { Id = principalId, Name = name, DisplayName = "Development user" };
            var account = new AccountEntity
            {
                Id = accountId, PrincipalId = principalId, BackendId = "development", BackendType = "demo",
                Address = $"{name}@example.test", DisplayName = "Development mailbox"
            };
            _demoMailbox.EnsureAccount(accountId);
            database.PrincipalEntities.Add(principal);
            database.AccountEntities.Add(account);
            database.FolderEntities.AddRange(
                CreateFolder(accountId, "Inbox", "inbox"),
                CreateFolder(accountId, "Sent", "sent"),
                CreateFolder(accountId, "Drafts", "drafts"),
                CreateFolder(accountId, "Trash", "trash"),
                CreateFolder(accountId, "Archive", "archive"),
                CreateFolder(accountId, "Junk", "junk"));
            database.UserSettingsEntities.Add(new UserSettingsEntity
            {
                PrincipalId = principalId, Etag = NewEtag(), ValuesJson = "{}"
            });
            database.SaveChanges();
            return principalId;
        }

        FolderEntity CreateFolder(Guid accountId, string label, string role)
        {
            var (total, unread) = _demoMailbox.Counts(accountId, role);
            return new FolderEntity { Id = Guid.CreateVersion7(), AccountId = accountId, Name = label, Role = role,
                Total = total, Unread = unread, IsSelectable = true };
        }
    }

    public PrincipalDto GetPrincipal(PrincipalScope scope)
    {
        lock (Gate)
        {
            var row = database.PrincipalEntities.AsNoTracking().SingleOrDefault(value => value.Id == scope.PrincipalId)
                ?? throw new KeyNotFoundException("Unknown principal.");
            return new(row.Id, row.Name, row.DisplayName);
        }
    }

    public IReadOnlyList<AccountDto> GetAccounts(PrincipalScope scope)
    {
        lock (Gate)
        {
            return database.AccountEntities.AsNoTracking().Where(row => row.PrincipalId == scope.PrincipalId)
                .OrderBy(row => row.Address)
                .Select(row => new AccountDto(row.Id, row.PrincipalId, row.BackendId, row.BackendType, row.Address, row.DisplayName))
                .ToArray();
        }
    }

    public IReadOnlyList<FolderDto> GetFolders(PrincipalScope scope)
    {
        lock (Gate)
        {
            var accountIds = database.AccountEntities.AsNoTracking().Where(row => row.PrincipalId == scope.PrincipalId)
                .Select(row => row.Id).ToArray();
            return database.FolderEntities.AsNoTracking().Where(row => accountIds.Contains(row.AccountId))
                .AsEnumerable()
                .OrderBy(row => row.AccountId)
                .ThenBy(row => FolderOrder(row.Role))
                .Select(row => new FolderDto(row.Id, row.AccountId, row.Name, row.ParentId, row.Role,
                    row.Total, row.Unread, row.IsSelectable)).ToArray();
        }
    }

    public SettingsDto GetSettings(PrincipalScope scope)
    {
        lock (Gate)
        {
            var entity = database.UserSettingsEntities.AsNoTracking().SingleOrDefault(row => row.PrincipalId == scope.PrincipalId)
                ?? throw new KeyNotFoundException("Unknown principal.");
            return ToSettings(entity);
        }
    }

    public (bool Matched, SettingsDto Current) UpdateSettings(PrincipalScope scope, SettingsPatch patch,
        IReadOnlyCollection<string>? ifMatch = null)
    {
        lock (Gate)
        {
            var entity = database.UserSettingsEntities.SingleOrDefault(row => row.PrincipalId == scope.PrincipalId)
                ?? throw new KeyNotFoundException("Unknown principal.");
            var current = ToSettings(entity);
            if (ifMatch is not null && !ifMatch.Contains("*") && !ifMatch.Contains(current.Etag))
                return (false, current);

            var updated = patch.Apply(current.ExplicitValues);
            if (current.ExplicitValues.Count != updated.Count || updated.Any(pair =>
                !current.ExplicitValues.TryGetValue(pair.Key, out var value) || value != pair.Value))
            {
                entity.Etag = NewEtag();
                entity.ValuesJson = JsonSerializer.Serialize(updated);
                database.SaveChanges();
                current = ToSettings(entity);
            }
            return (true, current);
        }
    }

    public void RefreshDemoFolders(PrincipalScope scope)
    {
        lock (Gate)
        {
            var accountIds = database.AccountEntities.AsNoTracking().Where(row => row.PrincipalId == scope.PrincipalId)
                .Select(row => row.Id).ToArray();
            var folders = database.FolderEntities.Where(row => accountIds.Contains(row.AccountId)).ToArray();
            foreach (var folder in folders)
            {
                var counts = _demoMailbox.Counts(folder.AccountId, folder.Role);
                folder.Total = counts.Total;
                folder.Unread = counts.Unread;
            }
            database.SaveChanges();
        }
    }

    public bool CanAccessAccount(PrincipalScope principal, Guid accountId)
    {
        lock (Gate)
            return database.AccountEntities.Any(row => row.Id == accountId && row.PrincipalId == principal.PrincipalId);
    }

    public AccountScope RequireAccount(PrincipalScope principal, Guid accountId) =>
        CanAccessAccount(principal, accountId)
            ? new AccountScope(principal.PrincipalId, accountId)
            : throw new KeyNotFoundException("Unknown account.");

    public SessionDto? FindSession(string secret)
    {
        var hash = Hash(secret);
        lock (Gate)
        {
            var entity = database.SessionEntities.SingleOrDefault(row => row.SecretHash == hash);
            if (entity is null) return null;
            var now = clock.GetUtcNow();
            if (IsExpired(entity, now))
            {
                database.SessionEntities.Remove(entity);
                database.SaveChanges();
                return null;
            }
            if (now > entity.LastActivityAt)
            {
                entity.LastActivityAt = now;
                database.SaveChanges();
            }
            return ToSession(entity);
        }
    }

    public SessionCreationDto CreateSession(Guid principalId, bool sharedComputer = false)
    {
        lock (Gate)
        {
            if (!database.PrincipalEntities.Any(row => row.Id == principalId))
                throw new KeyNotFoundException("Unknown principal.");
            var now = clock.GetUtcNow();
            var expired = database.SessionEntities.AsEnumerable().Where(row => IsExpired(row, now)).ToArray();
            if (expired.Length != 0) database.SessionEntities.RemoveRange(expired);
            var active = database.SessionEntities.Where(row => row.PrincipalId == principalId).OrderBy(row => row.CreatedAt).ToArray();
            if (active.Length >= MaxSessions) database.SessionEntities.Remove(active[0]);
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var entity = new SessionEntity
            {
                Id = Guid.CreateVersion7(), PrincipalId = principalId, SecretHash = Hash(secret), CreatedAt = now,
                LastActivityAt = now, AbsoluteExpiresAt = now + _limits.AbsoluteTimeout,
                IdleTimeout = sharedComputer ? TimeSpan.FromHours(1) : _limits.IdleTimeout, SharedComputer = sharedComputer
            };
            database.SessionEntities.Add(entity);
            database.SaveChanges();
            return new(ToSession(entity), secret);
        }
    }

    public void EndSession(SessionDto session)
    {
        lock (Gate)
        {
            var entity = database.SessionEntities.SingleOrDefault(row => row.Id == session.Id && row.PrincipalId == session.PrincipalId);
            if (entity is not null) { database.SessionEntities.Remove(entity); database.SaveChanges(); }
        }
    }

    public void EndSessionsForPrincipal(PrincipalScope scope)
    {
        lock (Gate)
        {
            var entities = database.SessionEntities.Where(row => row.PrincipalId == scope.PrincipalId).ToArray();
            if (entities.Length != 0) { database.SessionEntities.RemoveRange(entities); database.SaveChanges(); }
        }
    }

    private static SettingsDto ToSettings(UserSettingsEntity row)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(row.ValuesJson)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return new(row.Etag, values.AsReadOnly());
    }

    private static SessionDto ToSession(SessionEntity row) => new(row.Id, row.PrincipalId, row.CreatedAt,
        row.AbsoluteExpiresAt, row.LastActivityAt, row.IdleTimeout, row.SharedComputer);
    private static bool IsExpired(SessionEntity row, DateTimeOffset now) => now >= row.AbsoluteExpiresAt || now - row.LastActivityAt >= row.IdleTimeout;
    private static string NewEtag() => $"\"{Guid.CreateVersion7():N}\"";
    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static int FolderOrder(string role) => role switch
    {
        "inbox" => 0,
        "sent" => 1,
        "drafts" => 2,
        "trash" => 3,
        "archive" => 4,
        "junk" => 5,
        _ => 100
    };
}
