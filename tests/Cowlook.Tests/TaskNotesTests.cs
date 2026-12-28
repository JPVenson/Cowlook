using Cowlook.Contracts;
using Cowlook.Server.Services.Groupware;
using Xunit;

namespace Cowlook.Tests;

public sealed class TaskNotesTests
{
    [Theory]
    [InlineData(null, null, 0)]
    [InlineData("Only notes", "Only notes", 0)]
    [InlineData("- [ ] One\n- [x] Two", null, 2)]
    [InlineData("Notes\n\n- [ ] One\n", "Notes", 1)]
    [InlineData("Notes\r\n[X] One", "Notes", 1)]
    [InlineData("- [ ] Inside\nof the notes", "- [ ] Inside\nof the notes", 0)]
    [InlineData("- [ ]", "- [ ]", 0)]
    public void Steps_are_the_last_lines_of_a_description(string? description, string? notes, int steps)
    {
        var (foundNotes, foundSteps) = TaskNotes.Split(description);
        Assert.Equal((notes, steps), (foundNotes, foundSteps.Count));
    }

    [Theory]
    [InlineData("Notes\nin two lines")]
    [InlineData(null)]
    public void What_was_joined_is_taken_apart_again(string? notes)
    {
        TaskStep[] steps = [new("Buy paint", true), new("Find [the] brush")];
        var (foundNotes, foundSteps) = TaskNotes.Split(TaskNotes.Join(notes, steps));
        Assert.Equal(notes, foundNotes);
        Assert.Equal(steps, foundSteps);
        Assert.Null(TaskNotes.Join(" ", []));
    }
}
