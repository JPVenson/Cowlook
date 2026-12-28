using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

/// <summary>A list in its order, as long as nothing in its folders has changed.</summary>
/// <param name="State">See <see cref="Contracts.MessageWindow.QueryState"/>.</param>
/// <param name="Rows">The message that stands for each row.</param>
internal sealed record MessageOrder(string State, IReadOnlyList<MessagePlaceDto> Rows, bool IsCollapsed, bool WasBodySearched);
