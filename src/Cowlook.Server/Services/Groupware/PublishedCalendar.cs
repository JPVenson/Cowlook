namespace Cowlook.Server.Services.Groupware;

/// <param name="Version">Changes with the content.</param>
/// <param name="File">Null if the reader has this version already.</param>
public sealed record PublishedCalendar(string Version, ExportFile? File);
