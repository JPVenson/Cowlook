using System.Net;

namespace Cowlook.Integration.Tests;

/// <summary>A valid request for one operation.</summary>
/// <param name="Text">Method, path below the API root and body. <c>{name}</c> stands for an id of <see cref="ApiRequests.ReadIdsAsync"/>.</param>
/// <param name="SecondAnswer">What the same request is answered with once more. Null for a read.</param>
/// <param name="IgnoresUnknown">Ids that mean nothing to the caller are left out instead of being an error.</param>
/// <param name="IsSessionOver">Whether nobody of this person is signed in afterwards.</param>
/// <param name="IsFile">The body is a file and not JSON.</param>
internal sealed record ApiRequest(string Text, HttpStatusCode? SecondAnswer = null, bool IgnoresUnknown = false, bool IsSessionOver = false,
    bool IsFile = false);
