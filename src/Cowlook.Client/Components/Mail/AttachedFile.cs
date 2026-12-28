using Cowlook.Contracts;

namespace Cowlook.Client.Components.Mail;

/// <summary>What cowlook can do with an attached file besides showing it.</summary>
internal static class AttachedFile
{
    public static bool HasContacts(AttachmentSummary file) => file.MediaType is "text/vcard" or "text/x-vcard" or "text/directory" || HasExtension(file, ".vcf", ".vcard");

    public static bool HasEvents(AttachmentSummary file) => file.MediaType is "text/calendar" || HasExtension(file, ".ics", ".ical");

    private static bool HasExtension(AttachmentSummary file, params ReadOnlySpan<string> extensions)
    {
        foreach (var extension in extensions)
        {
            if (file.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
