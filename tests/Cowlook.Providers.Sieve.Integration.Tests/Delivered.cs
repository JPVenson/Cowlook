using MailKit;
using MimeKit;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <param name="Flags">Only read and flagged.</param>
internal sealed record Delivered(string Folder, MessageFlags Flags, MimeMessage Message);
