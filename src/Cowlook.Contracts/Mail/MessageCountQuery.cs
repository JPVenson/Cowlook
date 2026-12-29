using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Filter">The mail server is not asked, so words count only where cowlook knows them itself: subject, people and first lines.</param>
public sealed record MessageCountQuery([Required] MessageScope Scope, MessageFilter? Filter = null);
