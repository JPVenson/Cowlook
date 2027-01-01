namespace Cowlook.Contracts;

/// <summary>What somebody has in SOGo, and what would become of it here. Nothing has happened yet.</summary>
/// <param name="Version">Of the filters at the mail server. Taking over names it.</param>
/// <param name="HasSettings">The settings of SOGo were read. Without them only its script is known, which has neither names nor signatures nor what is switched off.</param>
/// <param name="HasFilters">Something of SOGo filters, answers or sends on mail, or did so before cowlook.</param>
/// <param name="AutomaticReply">Null if there is none.</param>
/// <param name="Forwarding">Null if there is none.</param>
/// <param name="SettingsAddress">Where the browser of the person gets the settings, or null if the server has no SOGo.</param>
public sealed record SogoImport(
    string Version, bool HasSettings, bool HasFilters, IReadOnlyList<SogoImportFilter> Filters, SogoImportReply? AutomaticReply, SogoImportForwarding? Forwarding,
    IReadOnlyList<SogoImportSignature> Signatures, string? SettingsAddress);
