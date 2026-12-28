using System.Net;

namespace Cowlook.Integration.Tests;

/// <summary>A valid request for one operation.</summary>
/// <param name="Text">Method, path below the API root and body. <c>{name}</c> stands for an id of <see cref="ApiRequests.ReadIdsAsync"/>.</param>
/// <param name="SecondAnswer">What the same request is answered with once more. Null for a read.</param>
/// <param name="IgnoresUnknown">Ids that mean nothing to the caller are left out instead of being an error.</param>
/// <param name="IsSessionOver">Whether nobody of this person is signed in afterwards.</param>
/// <param name="IsFile">The body is a file and not JSON.</param>
/// <param name="IfMatch">Value of the header of this name.</param>
/// <param name="Refusal">What the request is answered with in a mailbox that has nothing it could work on, as those of the tests.</param>
/// <param name="ValidatedId">An id a person can correct. An unknown one is an error of the body, whoever it belongs to.</param>
internal sealed record ApiRequest(string Text, HttpStatusCode? SecondAnswer = null, bool IgnoresUnknown = false, bool IsSessionOver = false,
    bool IsFile = false, string? IfMatch = null, HttpStatusCode? Refusal = null, string? ValidatedId = null);
