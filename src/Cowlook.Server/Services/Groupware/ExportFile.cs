namespace Cowlook.Server.Services.Groupware;

/// <param name="Content">Whoever gets it closes it, and then it is gone.</param>
public sealed record ExportFile(Stream Content, string Name);
