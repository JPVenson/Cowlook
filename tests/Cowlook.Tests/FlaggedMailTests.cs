using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The flagged messages in the to-do list, without a server.</summary>
public sealed class FlaggedMailTests : IDisposable
{
    private readonly FakeTab _tab = new();
    private readonly ClientServiceTests.FakeMailRepository _repository = new();
    private readonly ClientSession _session;
    private readonly MailService _mail;
    private readonly FlaggedMailService _flagged;
    private IReadOnlyList<MessageRow> _rows = [];

    public FlaggedMailTests()
    {
        _session = new(_tab);
        _mail = new(_repository, _session, TimeProvider.System);
        _flagged = new(_repository, _mail, _tab, _session);
        _repository.Query = query => Task.FromResult(new MessageWindow("state", _rows.Count, query.Position, false, [.. _rows.Skip(query.Position).Take(query.Limit)], null, IsComplete: true));
        _rows = ClientServiceTests.FakeMailRepository.Window(new(new()), 3, "row").Items;
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task Every_folder_but_junk_and_trash_is_asked_for_flags()
    {
        // Right after the first sign-in there are no folders, and asking for none would mean all.
        await _flagged.OpenAsync();
        Assert.Equal((false, 0), (_flagged.IsLoaded, _repository.QueryCount));
        var folders = await OpenMailAsync("inbox", "archive", "junk", "trash", null);
        await _flagged.RefreshAsync();
        Assert.Equal([folders[0].Id, folders[1].Id, folders[4].Id], _repository.LastQuery!.Scope.FolderIds!);
        Assert.Equal((true, false, 3), (_repository.LastQuery.Filter!.IsFlagged, _repository.LastQuery.CollapseThreads, _flagged.Total));
    }

    [Fact]
    public async Task A_removed_flag_can_be_given_back()
    {
        await OpenMailAsync("inbox");
        await _flagged.OpenAsync();
        var message = _flagged.Messages[1];
        var stored = _rows;
        _rows = [.. _rows.Where(row => row.Message.Id != message.Id)];
        await _flagged.SetFlaggedAsync(message, false);
        Assert.Equal(("setFlagged", false), (_repository.LastBatch!.Action.Type, _repository.LastBatch.Action.Value));
        Assert.Equal((2, message), (_flagged.Total, Assert.Single(_flagged.Done)));
        _rows = stored;
        await _flagged.SetFlaggedAsync(message, true);
        Assert.Equal((3, 0), (_flagged.Total, _flagged.Done.Count));
        Assert.Equal(3, _flagged.Messages.Count);

        // Somebody who comes back sees only what has a flag.
        _rows = [];
        await _flagged.SetFlaggedAsync(message, false);
        _flagged.Leave();
        await _flagged.OpenAsync();
        Assert.Equal((0, 0, 0), (_flagged.Total, _flagged.Messages.Count, _flagged.Done.Count));
    }

    [Fact]
    public async Task A_flag_the_server_does_not_remove_comes_back()
    {
        await OpenMailAsync("inbox");
        await _flagged.OpenAsync();
        _repository.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));
        await _flagged.SetFlaggedAsync(_flagged.Messages[0], false);
        Assert.Equal((true, 3, 0), (_flagged.HasWriteError, _flagged.Messages.Count, _flagged.Done.Count));
        _flagged.ForgetError();
        Assert.False(_flagged.HasWriteError);
    }

    [Fact]
    public async Task A_message_that_is_flagged_once_more_elsewhere_is_open_again()
    {
        await OpenMailAsync("inbox");
        await _flagged.OpenAsync();
        var (message, stored) = (_flagged.Messages[0], _rows);
        _rows = [.. _rows.Skip(1)];
        await _flagged.SetFlaggedAsync(message, false);
        Assert.Single(_flagged.Done);
        _rows = stored;
        _tab.Raise(StateTypes.Message);
        Assert.Equal((3, 0), (_flagged.Messages.Count, _flagged.Done.Count));
    }

    [Fact]
    public async Task More_than_a_page_is_read_on_demand()
    {
        await OpenMailAsync("inbox");
        _rows = ClientServiceTests.FakeMailRepository.Window(new(new(), Limit: 200), 200, "row").Items;
        _rows = [.. _rows, .. ClientServiceTests.FakeMailRepository.Window(new(new(), Limit: 200), 130, "more").Items];
        await _flagged.OpenAsync();
        Assert.Equal((330, 100, true), (_flagged.Total, _flagged.Messages.Count, _flagged.HasMore));
        await _flagged.ReadMoreAsync();
        Assert.Equal((330, 300, true), (_flagged.Total, _flagged.Messages.Count, _flagged.HasMore));
        await _flagged.ReadMoreAsync();
        Assert.Equal((330, 330, false), (_flagged.Total, _flagged.Messages.Count, _flagged.HasMore));
    }

    private async Task<FolderSummary[]> OpenMailAsync(params string?[] roles)
    {
        FolderSummary[] folders = [.. roles.Select(role => new FolderSummary(Guid.CreateVersion7(), Guid.Empty, role ?? "Projects", null, role, 0, 0))];
        await _mail.OpenAsync(folders);
        return folders;
    }
}
