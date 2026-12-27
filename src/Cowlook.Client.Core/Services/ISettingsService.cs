using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The view settings. Shows only what the server confirmed.</summary>
public interface ISettingsService
{
    string Theme { get; }
    string Language { get; }
    string Density { get; }
    string LeadingElement { get; }
    int PreviewLines { get; }
    bool SenderFirst { get; }
    string RowLayout { get; }
    string ReadingPosition { get; }
    bool IsSaving { get; }
    bool HasWriteError { get; }

    /// <summary>Takes over a document that another call has loaded.</summary>
    void Show(SettingsDocument document);

    Task SetThemeAsync(string value);
    Task SetLanguageAsync(string value);
    Task SetDensityAsync(string value);
    Task SetLeadingElementAsync(string value);
    Task SetPreviewLinesAsync(int value);
    Task SetSenderFirstAsync(bool value);
    Task SetRowLayoutAsync(string value);
    Task SetReadingPositionAsync(string value);
}
