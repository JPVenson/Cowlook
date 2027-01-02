using System.Text.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Takes over filters, automatic reply, forwarding and signatures from SOGo.</summary>
public interface ISogoImportService
{
    /// <summary>Shows what there is and what would become of it.</summary>
    /// <param name="settings">What <see cref="SogoFile"/> has found in a file, or null to ask the server.</param>
    /// <returns>What was found, or a constant of <see cref="ProblemCodes"/>.</returns>
    Task<(SogoImport? Found, string? Problem)> LookAsync(Guid accountId, JsonElement? settings);

    /// <summary>Takes over what the person has chosen, and reads rules and senders again.</summary>
    /// <returns>The detail is what the mail server has said, if it has refused something.</returns>
    Task<(SogoImportResult? Result, string? Problem, string? Detail)> TakeAsync(Guid accountId, SogoImport seen, JsonElement? settings, bool takesFilters, IReadOnlyList<string> signatures);
}
