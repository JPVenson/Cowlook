using Cowlook.Client.Core.Services.Calendars;
using Xunit;

namespace Cowlook.Tests;

public sealed class TypedTimeTests
{
    [Theory]
    [InlineData("9", "09:00")]
    [InlineData("14", "14:00")]
    [InlineData("0", "00:00")]
    [InlineData("930", "09:30")]
    [InlineData("0930", "09:30")]
    [InlineData("1430", "14:30")]
    [InlineData("9:30", "09:30")]
    [InlineData(" 9.05 ", "09:05")]
    [InlineData("9h30", "09:30")]
    [InlineData("14h", "14:00")]
    [InlineData("17 Uhr", "17:00")]
    [InlineData("17.15 Uhr", "17:15")]
    [InlineData("2pm", "14:00")]
    [InlineData("2 p.m.", "14:00")]
    [InlineData("230p", "14:30")]
    [InlineData("12am", "00:00")]
    [InlineData("12:15 PM", "12:15")]
    [InlineData("24", null)]
    [InlineData("9:60", null)]
    [InlineData("14pm", null)]
    [InlineData("0am", null)]
    [InlineData("12345", null)]
    [InlineData("noon", null)]
    [InlineData("", null)]
    [InlineData("-1", null)]
    public void Times_are_read_as_people_write_them(string text, string? expected) =>
        Assert.Equal(expected, TypedTime.TryRead(text, hasHalves: false, new(8, 0), out var time) ? time.ToString("HH:mm", null) : null);

    [Theory]
    [InlineData("2", 15, "14:00")]
    [InlineData("2", 9, "02:00")]
    [InlineData("230", 15, "14:30")]
    [InlineData("2am", 15, "02:00")]
    [InlineData("12", 9, "12:00")]
    [InlineData("14", 9, "14:00")]
    public void Without_a_half_of_the_day_the_one_from_before_is_meant(string text, int before, string expected)
    {
        Assert.True(TypedTime.TryRead(text, hasHalves: true, new(before, 0), out var time));
        Assert.Equal(expected, time.ToString("HH:mm", null));
    }

    [Theory]
    [InlineData("2027-03-28T02:30", "2027-03-28T03:30", false)]
    [InlineData("2027-03-28T03:00", null, false)]
    [InlineData("2027-10-31T02:30", null, true)]
    [InlineData("2027-10-31T03:00", null, false)]
    [InlineData("2027-06-01T02:30", null, false)]
    public void The_nights_in_which_the_clocks_change_are_known(string local, string? instead, bool isTwice)
    {
        var time = DateTime.Parse(local, null);
        Assert.Equal((instead is null ? (DateTime?)null : DateTime.Parse(instead, null), isTwice), (ClockChanges.FindInstead(time, "Europe/Berlin"), ClockChanges.IsTwice(time, "Europe/Berlin")));
        Assert.Null(ClockChanges.FindInstead(time, "Mars/Olympus"));
    }

    [Theory]
    [InlineData("02:30", "03:00", "03:30", "04:00")]
    [InlineData("02:30", "05:00", "03:30", "05:00")]
    [InlineData("01:45", "02:45", "01:45", "03:45")]
    [InlineData("02:15", "02:45", "03:15", "03:45")]
    [InlineData("09:00", "10:00", "09:00", "10:00")]
    [InlineData("09:00", "08:00", "09:00", "08:00")]
    public void An_event_in_the_hour_that_is_left_out_keeps_an_end_after_its_start(string start, string end, string newStart, string newEnd)
    {
        var day = new DateTime(2027, 3, 28);
        Assert.Equal((day + TimeSpan.Parse(newStart, null), day + TimeSpan.Parse(newEnd, null)), ClockChanges.Settle(day + TimeSpan.Parse(start, null), day + TimeSpan.Parse(end, null), "Europe/Berlin"));
    }
}
