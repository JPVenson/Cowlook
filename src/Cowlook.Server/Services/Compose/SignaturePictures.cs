using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Pictures of signatures and templates. They are stored once. The stored text names them by content ids of a domain of their own, the
/// editor by addresses, and every message that shows one gets a copy, because it leaves with it whatever happens to the signature.
/// </summary>
internal sealed partial class SignaturePictures(ISignaturePictureRepository pictures, TimeProvider clock)
{
    private const int MaxCount = 200;

    public static string AddressOf(Guid picture) => $"/{Routes.ApiPrefix}/images/signatures/{picture}";

    public static string ContentIdOf(Guid picture) => $"{picture:N}@signature.cowlook";

    /// <summary>The picture behind an address in a text, or null if that is something else.</summary>
    public static Guid? Find(string address) => Address().Match(address) is { Success: true } match && match.Index + match.Length == address.Length ? Guid.Parse(match.Groups[1].Value) : null;

    public static IEnumerable<Guid> FindAll(string html) => Address().Matches(html).Select(match => Guid.Parse(match.Groups[1].Value)).Distinct();

    /// <summary>A stored text as the editor takes it.</summary>
    public static string Show(string html) => Reference().Replace(html, match => AddressOf(Guid.ParseExact(match.Groups[1].Value, "N")));

    public Task<IReadOnlySet<Guid>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) => pictures.ListAsync(scope, cancellationToken);

    public Task<SignaturePictureDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) => pictures.FindAsync(scope, id, cancellationToken);

    public async Task<MessageFile> OpenAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await pictures.FindAsync(scope, id, cancellationToken) is { } picture ? new(new MemoryStream(picture.Content), "picture") : throw new ResourceNotFoundException("picture");

    public async Task<DraftAttachment> AddAsync(PrincipalScope scope, string name, Stream content, CancellationToken cancellationToken)
    {
        if ((await pictures.ListAsync(scope, cancellationToken)).Count >= MaxCount)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        }

        // One byte more than allowed is enough to know that it is too large.
        var bytes = new byte[SignatureRequest.MaxPictureBytes + 1];
        var length = await content.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken);
        if (length > SignatureRequest.MaxPictureBytes)
        {
            throw new RequestRefusedException(ProblemCodes.PayloadTooLarge);
        }

        if (RasterImage.Detect(bytes.AsSpan(0, Math.Min(length, RasterImage.SignatureLength))) is not { } mediaType)
        {
            throw new RequestRefusedException(ProblemCodes.UnsupportedMediaType);
        }

        var picture = new SignaturePictureDto(Guid.CreateVersion7(), mediaType, bytes[..length], clock.GetUtcNow());
        await pictures.AddAsync(scope, picture, cancellationToken);
        return new(picture.Id, FileNames.Clean(name), mediaType, length, IsInline: true, AddressOf(picture.Id));
    }

    [GeneratedRegex("/images/signatures/([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})")]
    private static partial Regex Address();

    [GeneratedRegex("cid:([0-9a-f]{32})(?:@|%40)signature\\.cowlook")]
    private static partial Regex Reference();
}
