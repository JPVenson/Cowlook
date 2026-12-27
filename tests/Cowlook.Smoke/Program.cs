using System.Text.Json;
using Cowlook.Core;
using Cowlook.Persistence;
using Microsoft.Extensions.Configuration;

var clock = new TestClock();
var db = new CowlookDbContext(clock);
var owner = new PrincipalScope(db.EnsureDevelopmentPrincipal());
var other = new PrincipalScope(db.EnsureDevelopmentPrincipal("second"));
var account = db.GetAccounts(owner).Single();

Require(db.EnsureDevelopmentPrincipal() == owner.PrincipalId, "a returning user keeps the same principal");
Require(!db.CanAccessAccount(other, account.Id), "foreign accounts are invisible");
Require(db.GetFolders(owner).Count == 6 && db.GetFolders(owner).All(f => f.AccountId == account.Id),
    "only the principal's own folders are listed");
Require(!db.GetFolders(other).Any(f => f.AccountId == account.Id), "a second user has distinct folders");
Require(db.GetFolders(owner).All(f => DemoMailbox.Counts(f.Role) == (f.Total, f.Unread)),
    "folder counts come from the sample mailbox");

var defaults = db.GetSettings(owner);
Require(defaults.ExplicitValues.Count == 0, "defaults are not saved as user choices");
Require(SettingsPatch.Effective(defaults.ExplicitValues, "appearance.theme") == "system"
    && SettingsPatch.Effective(defaults.ExplicitValues, "general.language") == "auto"
    && SettingsPatch.Effective(defaults.ExplicitValues, "mail.list.density") == "cozy", "shipped defaults");
var dark = Patch("""{"appearance":{"theme":"dark"},"general":{"language":"de"}}""");
var (matched, changed) = db.UpdateSettings(owner, dark, [defaults.Etag]);
Require(matched && changed.Etag != defaults.Etag && changed.ExplicitValues["appearance.theme"] == "dark",
    "a conditional patch updates settings and the ETag");
Require(defaults.ExplicitValues.Count == 0 && db.GetSettings(other).ExplicitValues.Count == 0,
    "the previous snapshot and other principals are isolated");
var compact = Patch("""{"mail":{"list":{"density":"compact"}}}""");
var stale = db.UpdateSettings(owner, compact, [defaults.Etag]);
var currentAfterStale = db.GetSettings(owner);
Require(!stale.Matched && currentAfterStale.Etag == changed.Etag
    && currentAfterStale.ExplicitValues.Count == changed.ExplicitValues.Count
    && currentAfterStale.ExplicitValues.All(pair => changed.ExplicitValues.TryGetValue(pair.Key, out var value)
        && value == pair.Value), "a stale ETag cannot overwrite a more recent update");
Require(db.UpdateSettings(owner, compact).Current.ExplicitValues.Count == 3, "independent changes merge");
var invalid = Patch("""{"general":{"language":"en"},"mail":{"list":{"density":"dense"}},"new":0}""");
Require(invalid.Errors.Count == 2 && invalid.Errors[0].Path == "/mail/list/density",
    "validation reports all invalid keys in a patch");
var rejected = false;
try
{
    db.UpdateSettings(owner, invalid);
}
catch (InvalidOperationException)
{
    rejected = true;
}
Require(rejected && db.GetSettings(owner).ExplicitValues["general.language"] == "de", "invalid patches are atomic");
Require(Patch("""{"general":{"language":"en","language":"de"}}""").Errors.Count == 1,
    "duplicate keys are invalid");
var reset = db.UpdateSettings(owner, Patch("""{"mail":null,"appearance":{"theme":null}}""")).Current;
Require(reset.ExplicitValues.Count == 1 && SettingsPatch.Effective(reset.ExplicitValues, "appearance.theme") == "system",
    "null resets branches and leaves to their defaults");
var outcomes = await Task.WhenAll(Task.Run(() => db.UpdateSettings(owner, compact, [reset.Etag])),
    Task.Run(() => db.UpdateSettings(owner, dark, [reset.Etag])));
Require(outcomes.Count(o => o.Matched) == 1, "only one writer can consume an ETag");

var regular = db.CreateSession(owner.PrincipalId);
var shared = db.CreateSession(owner.PrincipalId, sharedComputer: true);
Require(db.FindSession(regular.Secret) is not null && db.FindSession(shared.Secret) is not null, "sessions resolve");
clock.Advance(TimeSpan.FromHours(1));
Require(db.FindSession(shared.Secret) is null && db.FindSession(regular.Secret) is not null,
    "a shared computer has a one-hour idle limit");
clock.Advance(TimeSpan.FromDays(7));
Require(db.FindSession(regular.Secret) is null, "a regular session times out after one idle week");

var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Cowlook:Session:IdleTimeout"] = "00:10:00",
    ["Cowlook:Session:AbsoluteTimeout"] = "00:15:00"
}).Build();
var custom = new CowlookDbContext(clock, config);
var customId = custom.EnsureDevelopmentPrincipal();
var active = custom.CreateSession(customId);
var idle = custom.CreateSession(customId);
clock.Advance(TimeSpan.FromMinutes(8));
Require(custom.FindSession(active.Secret) is not null, "activity extends idle time");
clock.Advance(TimeSpan.FromMinutes(2));
Require(custom.FindSession(idle.Secret) is null && custom.FindSession(active.Secret) is not null,
    "the configured idle limit is enforced");
clock.Advance(TimeSpan.FromMinutes(5));
Require(custom.FindSession(active.Secret) is null, "activity never extends the absolute limit");

var one = db.CreateSession(owner.PrincipalId);
var two = db.CreateSession(owner.PrincipalId);
var unrelated = db.CreateSession(other.PrincipalId);
db.EndSession(one.Row);
Require(db.FindSession(one.Secret) is null && db.FindSession(two.Secret) is not null, "single sign-out");
db.EndSessionsForPrincipal(owner);
Require(db.FindSession(two.Secret) is null && db.FindSession(unrelated.Secret) is not null,
    "sign-out everywhere is limited to the principal");

Console.WriteLine("Cowlook smoke checks passed.");

static SettingsPatch Patch(string body)
{
    using var document = JsonDocument.Parse(body);
    return new SettingsPatch(document.RootElement);
}

static void Require(bool condition, string description)
{
    if (!condition)
    {
        throw new InvalidOperationException($"Smoke check failed: {description}");
    }
}

internal sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan elapsed) => _now += elapsed;
}
