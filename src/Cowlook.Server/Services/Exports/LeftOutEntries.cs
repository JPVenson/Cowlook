using System.IO.Compression;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Mail;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Services.Exports;

/// <summary>
/// Entries of a calendar nobody can read. In the file they would make all others unreadable, and without them something would be lost in
/// silence. So the calendar leaves in an archive, with each of them beside it as the server has it. That is rare: without one there is no archive.
/// </summary>
internal sealed class LeftOutEntries(ComposeFiles files, IStringLocalizer<ExportTexts> texts) : IAsyncDisposable
{
    private FileStream? _target;
    private ZipArchive? _archive;
    private int _count;

    public async Task AddAsync(string raw, CancellationToken cancellationToken)
    {
        _target ??= files.CreateTemporary();
        _archive ??= await ZipArchive.CreateAsync(_target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        await WriteAsync(_archive, texts["LeftOut.entry", ++_count], raw, cancellationToken);
    }

    /// <returns>The calendar itself if nothing was left out.</returns>
    public async Task<ExportFile> CompleteAsync(ExportFile calendar, CancellationToken cancellationToken)
    {
        if (_archive is null || _target is null)
        {
            return calendar;
        }

        await using (calendar.Content)
        {
            await using var entry = await _archive.CreateEntry(calendar.Name, CompressionLevel.Fastest).OpenAsync(cancellationToken);
            await calendar.Content.CopyToAsync(entry, cancellationToken);
        }

        await WriteAsync(_archive, texts["LeftOut.file"], texts["LeftOut.entries", _count, calendar.Name], cancellationToken);
        await _archive.DisposeAsync();
        await _target.FlushAsync(cancellationToken);
        _target.Position = 0;
        var content = _target;
        (_archive, _target) = (null, null);
        return new(content, FileNames.Clean($"{Path.GetFileNameWithoutExtension(calendar.Name)}.zip"));
    }

    public async ValueTask DisposeAsync()
    {
        if (_archive is not null)
        {
            await _archive.DisposeAsync();
        }

        if (_target is not null)
        {
            await _target.DisposeAsync();
        }
    }

    internal static async Task WriteAsync(ZipArchive archive, string name, string text, CancellationToken cancellationToken)
    {
        await using var entry = await archive.CreateEntry(name, CompressionLevel.Fastest).OpenAsync(cancellationToken);
        await using var writer = new StreamWriter(entry);
        await writer.WriteAsync(text.AsMemory(), cancellationToken);
    }
}
