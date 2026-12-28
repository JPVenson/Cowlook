using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Contracts;
using Cowlook.Core.Mail;
using Xunit;

namespace Cowlook.Tests;

public sealed class SharePresetsTests
{
    private static readonly string[] Actions = ["setRead", "copy", "setFlagged", "setPinned", "categorize", "delete", "archive", "move", "markJunk", "markNotJunk", "snooze"];

    [Fact]
    public void Every_simple_answer_is_recognised_again_and_everything_else_is_left_alone()
    {
        foreach (var preset in SharePresets.OfCalendars.Append(SharePresets.None))
        {
            Assert.Equal(preset, SharePresets.Of(ToShare(SharePresets.ForCalendar("a@example.org", preset))));
        }

        foreach (var preset in SharePresets.OfBooks.Append(SharePresets.None))
        {
            Assert.Equal(preset, SharePresets.Of(ToShare(SharePresets.ForBook("a@example.org", preset))));
        }

        foreach (var preset in SharePresets.OfFolders)
        {
            Assert.Equal(preset, SharePresets.Of(new FolderShare("a@example.org", "person", [.. SharePresets.ForFolder(preset).Reverse()])));
        }

        Assert.Equal(SharePresets.Custom, SharePresets.Of(ToShare(SharePresets.ForCalendar("a@example.org", SharePresets.Read) with { CanCreate = true })));
        Assert.Equal(SharePresets.Custom, SharePresets.Of(ToShare(SharePresets.ForBook("a@example.org", SharePresets.Edit) with { CanDelete = false })));
        Assert.Equal(SharePresets.Custom, SharePresets.Of(new FolderShare("a@example.org", "person", [FolderRightNames.Read])));
    }

    [Fact]
    public void Private_entries_stay_private_unless_somebody_says_otherwise()
    {
        Assert.All(new[] { SharePresets.Busy, SharePresets.Read, SharePresets.Edit }.Select(preset => SharePresets.ForCalendar("a@example.org", preset)),
            request => Assert.Equal((ShareLevels.Busy, ShareLevels.Busy), (request.Private, request.Confidential)));
        Assert.DoesNotContain(FolderRightNames.Administer, SharePresets.ForFolder(SharePresets.Editor));
    }

    /// <summary>The server turns one into the other by their place.</summary>
    [Fact]
    public void Names_of_rights_and_levels_stand_in_the_order_of_the_model()
    {
        Assert.Equal(Enum.GetNames<FolderRights>().Skip(1), FolderRightNames.All.Select(name => char.ToUpperInvariant(name[0]) + name[1..]));
        Assert.Equal(Enum.GetNames<Core.Calendar.ShareLevel>(), ShareLevels.All.Select(name => char.ToUpperInvariant(name[0]) + name[1..]));
    }

    [Fact]
    public void What_a_colleague_has_not_allowed_is_known_before_the_server_is_asked()
    {
        var folder = new FolderSummary(Guid.NewGuid(), Guid.Empty, "INBOX", null, null, 1, 1, IsShared: true, CanFlag: false, CanInsert: false, CanDelete: false);
        Assert.Equal(["setRead", "copy"], Actions.Where(folder.Allows));
        Assert.True((folder with { CanDelete = true }).Allows(new MessageAction("move")));
    }

    private static CalendarShare ToShare(CalendarShareRequest request) =>
        new(request.Person, "person", null, request.Normal, request.Private, request.Confidential, request.CanCreate, request.CanDelete);

    private static AddressBookShare ToShare(AddressBookShareRequest request) =>
        new(request.Person, "person", null, request.CanRead, request.CanEdit, request.CanCreate, request.CanDelete);
}
