using System.Text;

namespace Cowlook.Core.Rules;

/// <summary>Brings automatic replies and forwarding into the form that is stored, and finds everything that is wrong with them.</summary>
public static class MailboxSettingsValidation
{
    /// <param name="current">The stored reply. Saving it again after its period ended is no mistake.</param>
    public static Validated<AutomaticReply> Normalize(
        AutomaticReply proposed, AutomaticReply? current, MailboxSettingsCapabilities capabilities, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(capabilities);
        var found = new List<FilterIssue>();
        var issues = new IssueList(found);
        var reply = proposed with
        {
            Start = WholeSeconds(proposed.Start),
            End = WholeSeconds(proposed.End),
            Subject = Blank(proposed.Subject?.Trim()),
            Text = Blank(proposed.Text),
            ExternalText = Blank(proposed.ExternalText),

            // Markup without a word says nothing.
            Html = Blank(proposed.Text) is null ? null : Blank(proposed.Html),
            ExternalHtml = Blank(proposed.ExternalText) is null ? null : Blank(proposed.ExternalHtml)
        };
        if (!Enum.IsDefined(reply.Mode))
        {
            issues.Invalid("/mode", FilterIssueCodes.InvalidValue, "Unknown value.");
        }

        if (!Enum.IsDefined(reply.ExternalAudience))
        {
            issues.Invalid("/externalAudience", FilterIssueCodes.InvalidValue, "Unknown value.");
        }

        if (reply.ReplyIntervalDays is < 1 or > FilterLimits.MaxReplyIntervalDays)
        {
            issues.Invalid("/replyIntervalDays", FilterIssueCodes.OutOfRange, $"Between 1 and {FilterLimits.MaxReplyIntervalDays} days.");
        }

        if (reply.Subject?.Length > FilterLimits.MaxSubjectLength)
        {
            issues.Invalid("/subject", FilterIssueCodes.TooLong, $"At most {FilterLimits.MaxSubjectLength} characters.");
        }
        else if (reply.Subject is not null && !FilterText.IsSingleLine(reply.Subject))
        {
            issues.Invalid("/subject", FilterIssueCodes.InvalidCharacter, "Line breaks and control characters are not allowed.");
        }

        CheckText(issues, reply.Text, "/text");
        CheckText(issues, reply.ExternalText, "/externalText");
        CheckText(issues, reply.Html, "/html");
        CheckText(issues, reply.ExternalHtml, "/externalHtml");
        if (reply.Mode != AutomaticReplyMode.Disabled)
        {
            CheckEnabled(issues, reply, current, capabilities, now);
        }

        return new(reply, found);
    }

    /// <param name="current">The stored forwarding. Targets that are no longer allowed stay until they are removed.</param>
    public static Validated<MailForwarding> Normalize(
        MailForwarding proposed, MailForwarding? current, MailboxSettingsCapabilities capabilities, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(capabilities);
        ArgumentNullException.ThrowIfNull(context);
        var found = new List<FilterIssue>();
        var issues = new IssueList(found);
        if (!proposed.Enabled && proposed.Addresses is null or { Count: 0 })
        {
            return new(proposed with { Addresses = [] }, found);
        }

        if (proposed.Enabled && !capabilities.Forwarding)
        {
            issues.Unsupported("/enabled", "The mail server does not support forwarding.");
        }

        var accepted = current is not null && (current.Enabled || !proposed.Enabled) ? current.Addresses : [];
        var maximum = capabilities.Forwarding ? capabilities.MaxForwardingAddresses : FilterLimits.MaxForwardingAddresses;
        return new(proposed with { Addresses = issues.Targets(proposed.Addresses, maximum, accepted, context, "/addresses") }, found);
    }

    private static void CheckEnabled(
        IssueList issues, AutomaticReply reply, AutomaticReply? current, MailboxSettingsCapabilities capabilities, DateTimeOffset now)
    {
        if (!capabilities.AutomaticReply)
        {
            issues.Unsupported("/mode", "The mail server does not support automatic replies.");
        }

        if (reply.Text is null)
        {
            issues.Invalid("/text", FilterIssueCodes.Required, "An automatic reply needs a text.");
        }

        if (!capabilities.ExternalReply && (reply.ExternalAudience != ReplyAudience.All || reply.ExternalText is not null))
        {
            issues.Unsupported("/externalAudience", "The mail server cannot tell internal and external senders apart.");
        }

        if (reply.Mode != AutomaticReplyMode.Scheduled)
        {
            return;
        }

        if (!capabilities.ReplySchedule)
        {
            issues.Unsupported("/mode", "The mail server does not support a period.");
        }

        if (reply is { Start: null, End: null })
        {
            issues.Invalid("/start", FilterIssueCodes.Required, "A period needs a start or an end.");
        }
        else if (reply.End <= reply.Start)
        {
            issues.Invalid("/end", FilterIssueCodes.OutOfRange, "The end must be after the start.");
        }
        else if (reply.End <= now && !(current?.Mode == AutomaticReplyMode.Scheduled && current.End == reply.End))
        {
            issues.Invalid("/end", FilterIssueCodes.PeriodEnded, "The end is in the past.");
        }
    }

    private static void CheckText(IssueList issues, string? text, string pointer)
    {
        if (text is null)
        {
            return;
        }

        if (!FilterText.IsMultiLine(text))
        {
            issues.Invalid(pointer, FilterIssueCodes.InvalidCharacter, "Control characters are not allowed.");
        }
        else if (Encoding.UTF8.GetByteCount(text) > FilterLimits.MaxReplyBytes)
        {
            issues.Limit(pointer, FilterIssueCodes.TooLong, $"At most {FilterLimits.MaxReplyBytes / 1024} KiB.");
        }
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : FilterText.NormalizeLineBreaks(text);

    private static DateTimeOffset? WholeSeconds(DateTimeOffset? time) =>
        time is { } value ? DateTimeOffset.FromUnixTimeSeconds(value.ToUnixTimeSeconds()) : null;
}
