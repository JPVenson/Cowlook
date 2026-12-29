using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Several actions under one name.</summary>
public sealed class QuickStepsTests
{
    private static readonly FolderSummary Invoices = new(Guid.CreateVersion7(), Guid.Empty, "Invoices", null, null, 0, 0);
    private static readonly Category Team = new("team", "Team", "#107c10");

    [Fact]
    public void Every_kind_can_be_chosen_and_is_recognised_again()
    {
        Assert.All(QuickSteps.Kinds, kind => Assert.Equal(kind, QuickSteps.KindOf(QuickSteps.Create(kind))));

        // Whoever makes a copy out of a move does not have to choose the folder again.
        Assert.Equal(Invoices.Id, QuickSteps.Create("copy", new("move", FolderId: Invoices.Id)).FolderId);
        Assert.Null(QuickSteps.Create("archive", new("move", FolderId: Invoices.Id)).FolderId);
    }

    [Fact]
    public void What_takes_a_message_away_is_done_last_and_only_once()
    {
        QuickStepAction[] actions = [new("move", FolderId: Invoices.Id), new("setRead", true), new("categorize", Category: "team")];
        Assert.True(QuickSteps.IsComplete(actions));
        Assert.Equal(["setRead", "categorize", "move"], QuickSteps.Order(actions).Select(action => action.Type));
        Assert.False(QuickSteps.IsComplete([.. actions, new("archive")]));
        Assert.False(QuickSteps.IsComplete([new("move")]));
        Assert.False(QuickSteps.IsComplete([new("categorize")]));
        Assert.False(QuickSteps.IsComplete([]));
    }

    [Fact]
    public void A_step_does_nothing_if_something_it_names_is_gone()
    {
        var step = new QuickStep(Guid.CreateVersion7(), "File", [new("setFlagged", false), new("categorize", Category: "team"), new("move", FolderId: Invoices.Id)]);
        Assert.Equal([new("setFlagged", false), new("categorize", true, Category: "team"), new("move", FolderId: Invoices.Id)], QuickSteps.ToActions(step, [Invoices], [Team])!);
        Assert.Null(QuickSteps.ToActions(step, [], [Team]));
        Assert.Null(QuickSteps.ToActions(step, [Invoices with { IsSelectable = false }], [Team]));
        Assert.Null(QuickSteps.ToActions(step, [Invoices], []));
    }
}
