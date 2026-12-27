using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sessions;
using Xunit;

namespace Cowlook.Tests;

public sealed class SessionPolicyTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    private static readonly SessionPolicy Policy = new(IdleTimeout: TimeSpan.FromDays(7), AbsoluteTimeout: TimeSpan.FromDays(30));

    [Theory]
    [InlineData(false, 0, 0, null)]
    [InlineData(false, 0, 7 * 24 - 1, null)]
    [InlineData(false, 0, 7 * 24, SignInReasons.Idle)]
    [InlineData(false, 6 * 24, 12 * 24, null)]
    [InlineData(false, 30 * 24 - 1, 30 * 24, SignInReasons.Absolute)]
    [InlineData(true, 0, 1, SignInReasons.Idle)]
    [InlineData(true, 5, 5, null)]
    public void A_session_ends_at_the_first_limit_it_reaches(
        bool isSharedComputer, int lastActivityHour, int nowHour, string? expected)
    {
        var session = new SessionDto(SessionId.New(), PrincipalId.New(), "test", Start, Start.AddHours(lastActivityHour),
            Start + Policy.AbsoluteTimeout, isSharedComputer);
        Assert.Equal(expected, Policy.FindExpiry(session, Start.AddHours(nowHour)));
    }
}
