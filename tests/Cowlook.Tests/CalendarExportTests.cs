using System.Globalization;
using System.IO.Compression;
using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Exports;
using Cowlook.Server.Services.Groupware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace Cowlook.Tests;

public sealed class CalendarExportTests : IDisposable
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"calendar-export-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Theory]
    [InlineData("en-GB", "Left out")]
    [InlineData("de-DE", "Nicht enthalten")]
    public async Task What_cannot_be_read_leaves_beside_the_calendar(string culture, string name)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var texts = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider().GetRequiredService<IStringLocalizer<ExportTexts>>();
        var files = new ComposeFiles(new StorageOptions(_root, "", null!, 0, 0));
        await using var others = new LeftOutEntries(files, texts);
        var calendar = new ExportFile(new MemoryStream(Encoding.UTF8.GetBytes("BEGIN:VCALENDAR")), "Work.ics");
        Assert.Same(calendar, await others.CompleteAsync(calendar, _token));

        await others.AddAsync("BEGIN:VEVENT, broken", _token);
        await others.AddAsync("nonsense", _token);
        var result = await others.CompleteAsync(calendar, _token);
        Assert.Equal("Work.zip", result.Name);
        await using var archive = new ZipArchive(result.Content, ZipArchiveMode.Read);
        Assert.Equal([$"{name} 1.ics", $"{name} 2.ics", "Work.ics", $"{name}.txt"], archive.Entries.Select(entry => entry.FullName));
        Assert.Equal("BEGIN:VEVENT, broken", await ReadAsync(0));
        Assert.Equal("BEGIN:VCALENDAR", await ReadAsync(2));
        Assert.Contains(": 2. ", await ReadAsync(3), StringComparison.Ordinal);

        async Task<string> ReadAsync(int index)
        {
            using var reader = new StreamReader(await archive.Entries[index].OpenAsync(_token));
            return await reader.ReadToEndAsync(_token);
        }
    }
}
