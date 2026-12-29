using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

/// <param name="Messages">The oldest first.</param>
/// <param name="Name">Of the archive, safe as a file name.</param>
public sealed record FolderExport(AccountScope Account, FolderDto Folder, IReadOnlyList<MessageId> Messages, string Name);
