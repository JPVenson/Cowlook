using System.Net;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sogo;
using Cowlook.Server.Services.Compose;

namespace Cowlook.Server.Services.Sogo;

/// <summary>Signatures SOGo keeps with its senders. Here they are in a library, and a sender names one of them.</summary>
internal sealed partial class SogoSignatures(ISenderService senders, IPlainTextConverter plain)
{
    private const int MostPictures = 10, LongestHtml = 100_000, LongestName = 100;

    public async Task<IReadOnlyList<SogoImportSignature>> DescribeAsync(PrincipalScope scope, AccountDto account, IReadOnlyList<SogoSignature> signatures, CancellationToken cancellationToken)
    {
        if (signatures.Count == 0)
        {
            return [];
        }

        var known = (await senders.GetOptionsAsync(scope, cancellationToken)).Signatures;
        return [.. signatures.Select(signature =>
        {
            var html = ToHtml(signature.Text);
            return new SogoImportSignature(signature.Address, plain.ToText(Picture().Replace(html, "")).Trim(), html.Contains("<img", StringComparison.OrdinalIgnoreCase), Find(known, account, signature) is not null);
        })];
    }

    /// <returns>How many were added.</returns>
    public async Task<int> TakeAsync(PrincipalScope scope, AccountDto account, SogoSettings settings, IReadOnlyList<string> wanted, CancellationToken cancellationToken)
    {
        var (options, count) = (await senders.GetOptionsAsync(scope, cancellationToken), 0);
        foreach (var signature in settings.Signatures.Where(signature => wanted.Contains(signature.Address, StringComparer.OrdinalIgnoreCase)))
        {
            if (Find(options.Signatures, account, signature) is not null)
            {
                continue;
            }

            var html = await KeepPicturesAsync(scope, ToHtml(signature.Text), cancellationToken);
            if (html.Length > LongestHtml)
            {
                throw new RequestRefusedException(ProblemCodes.PayloadTooLarge, $"The signature of {signature.Address} is too long.");
            }

            options = await senders.PutSignatureAsync(scope, new(Id: null, account.Id.Value, NameOf(signature), html), cancellationToken);
            count++;
            if (Find(options.Signatures, account, signature) is { } added)
            {
                options = await AssignAsync(scope, account, settings, signature, added.Id, options, cancellationToken);
            }
        }

        return count;
    }

    /// <summary>Gives it to its sender. What somebody has chosen here stays.</summary>
    private async Task<SenderOptions> AssignAsync(
        PrincipalScope scope, AccountDto account, SogoSettings settings, SogoSignature signature, Guid id, SenderOptions options, CancellationToken cancellationToken)
    {
        if (options.Identities.FirstOrDefault(identity => identity.AccountId == account.Id.Value && identity.Address.Equals(signature.Address, StringComparison.OrdinalIgnoreCase)) is not { Origin: not "remembered" } sender)
        {
            // An address nobody may use here. The signature is in the library all the same.
            return options;
        }

        try
        {
            return await senders.PutIdentityAsync(scope, new(
                sender.Id == sender.AccountId ? null : sender.Id, sender.AccountId, sender.Address, sender.DisplayName ?? Limit(signature.Name, 200), sender.ReplyTo ?? FindAddress(signature.ReplyTo), sender.IsDefault,
                sender.SignatureForNew ?? (settings.SignsNew ? id : null), sender.SignatureForReply ?? (settings.SignsReplies ? id : null), sender.SentFolder, sender.IsHidden), cancellationToken);
        }
        catch (RequestRefusedException)
        {
            return options;
        }
    }

    /// <summary>SOGo writes pictures into the text. Here they are files beside it, as with every other signature.</summary>
    private async Task<string> KeepPicturesAsync(PrincipalScope scope, string html, CancellationToken cancellationToken)
    {
        foreach (var (picture, index) in Picture().Matches(html).Select(match => match.Value).Distinct().Select((picture, index) => (picture, index)).ToArray())
        {
            var address = index < MostPictures ? await KeepPictureAsync(scope, picture, cancellationToken) : null;
            html = html.Replace(picture, address ?? "", StringComparison.Ordinal);
        }

        return html;
    }

    private async Task<string?> KeepPictureAsync(PrincipalScope scope, string address, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new MemoryStream(Convert.FromBase64String(WebUtility.HtmlDecode(address[(address.IndexOf(',', StringComparison.Ordinal) + 1)..])));
            return (await senders.AddPictureAsync(scope, "sogo", content, cancellationToken)).Url;
        }
        catch (Exception exception) when (exception is FormatException or RequestRefusedException)
        {
            // Too large, or nothing every mail program shows. The text is worth more than the picture.
            return null;
        }
    }

    private static Signature? Find(IReadOnlyList<Signature> known, AccountDto account, SogoSignature signature) =>
        known.FirstOrDefault(other => other.AccountId == account.Id.Value && !other.IsTemplate && other.Name == NameOf(signature));

    private static string NameOf(SogoSignature signature) => Limit($"SOGo: {signature.Address}", LongestName)!;

    private static string? Limit(string? text, int length) => string.IsNullOrWhiteSpace(text) ? null : text.Length <= length ? text : text[..length];

    private static string? FindAddress(string? text) => text is not null && AddressPattern.IsAddress(text.Trim()) ? text.Trim() : null;

    /// <summary>Whoever writes plain text in SOGo has a signature without any formatting.</summary>
    private string ToHtml(string text) => Markup().IsMatch(text) ? text : plain.ToHtml(text);

    [GeneratedRegex("</?[a-zA-Z][^<>]*>")]
    private static partial Regex Markup();

    [GeneratedRegex("data:image/[a-zA-Z0-9.+-]{1,20};base64,[^\"'<>]+")]
    private static partial Regex Picture();
}
