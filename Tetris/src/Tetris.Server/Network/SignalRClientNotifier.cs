using Microsoft.AspNetCore.SignalR;
using Tetris.Contracts;

namespace Tetris.Server.Network;

/// <summary>Отправка сообщений клиентам через SignalR.</summary>
public sealed class SignalRClientNotifier : IClientNotifier
{
    private readonly IHubContext<GameHub> _hub;

    public SignalRClientNotifier(IHubContext<GameHub> hub) => _hub = hub;

    public Task LobbyAddedAsync(LobbyInfo lobby)
        => _hub.Clients.Group(GameHub.PlayersGroup).SendAsync(HubEvents.LobbyAdded, lobby);

    public Task LobbyRemovedAsync(Guid lobbyId)
        => _hub.Clients.Group(GameHub.PlayersGroup).SendAsync(HubEvents.LobbyRemoved, lobbyId);

    public Task MatchStartedAsync(string connectionId, MatchStartedDto dto)
        => _hub.Clients.Client(connectionId).SendAsync(HubEvents.MatchStarted, dto);

    public Task OpponentInputsAsync(string connectionId, OpponentInputsDto dto)
        => _hub.Clients.Client(connectionId).SendAsync(HubEvents.OpponentInputs, dto);

    public Task MatchEndedAsync(string connectionId, MatchEndedDto dto)
        => _hub.Clients.Client(connectionId).SendAsync(HubEvents.MatchEnded, dto);
}
