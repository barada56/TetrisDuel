using Microsoft.AspNetCore.SignalR.Client;
using Tetris.Client.Localization;
using Tetris.Contracts;
using Tetris.Core;

namespace Tetris.Client.Net;

/// <summary>Реализация подключения поверх SignalR (сообщения в JSON).</summary>
public sealed class SignalRGameConnection : IGameConnection
{
    private HubConnection? _hub;

    public event Action<LobbyInfo>? LobbyAdded;
    public event Action<Guid>? LobbyRemoved;
    public event Action<MatchStartedDto>? MatchStarted;
    public event Action<OpponentInputsDto>? OpponentInputs;
    public event Action<MatchEndedDto>? MatchEnded;
    public event Action<string>? ConnectionLost;

    public async Task ConnectAsync(Uri serverUri, CancellationToken cancellation)
    {
        // Автоматическое переподключение не используется: новое соединение для сервера — это новый игрок,
        // а матч после обрыва всё равно засчитывается как поражение.
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(serverUri, ProtocolInfo.HubPath))
            .Build();

        hub.On<LobbyInfo>(HubEvents.LobbyAdded, lobby => LobbyAdded?.Invoke(lobby));
        hub.On<Guid>(HubEvents.LobbyRemoved, id => LobbyRemoved?.Invoke(id));
        hub.On<MatchStartedDto>(HubEvents.MatchStarted, dto => MatchStarted?.Invoke(dto));
        hub.On<OpponentInputsDto>(HubEvents.OpponentInputs, dto => OpponentInputs?.Invoke(dto));
        hub.On<MatchEndedDto>(HubEvents.MatchEnded, dto => MatchEnded?.Invoke(dto));

        hub.Closed += error =>
        {
            ConnectionLost?.Invoke(error?.Message ?? Loc.Get("Net.ConnectionClosed"));
            return Task.CompletedTask;
        };

        await hub.StartAsync(cancellation);
        _hub = hub;
    }

    public Task<LoginResult> LoginAsync(string nickname)
        => Hub.InvokeAsync<LoginResult>(HubMethods.Login, nickname);

    public Task<CommandResult> CreateLobbyAsync(GameSettings settings)
        => Hub.InvokeAsync<CommandResult>(HubMethods.CreateLobby, settings);

    public Task<CommandResult> CancelLobbyAsync()
        => Hub.InvokeAsync<CommandResult>(HubMethods.CancelLobby);

    public Task<CommandResult> JoinLobbyAsync(Guid lobbyId)
        => Hub.InvokeAsync<CommandResult>(HubMethods.JoinLobby, lobbyId);

    public Task<CommandResult> SendInputsAsync(Guid matchId, int upToTick, InputDto[] inputs)
        => Hub.InvokeAsync<CommandResult>(HubMethods.SendInputs, matchId, upToTick, inputs);

    public Task<CommandResult> LeaveMatchAsync(Guid matchId)
        => Hub.InvokeAsync<CommandResult>(HubMethods.LeaveMatch, matchId);

    public async ValueTask DisposeAsync()
    {
        if (_hub != null)
            await _hub.DisposeAsync();
    }

    private HubConnection Hub => _hub ?? throw new InvalidOperationException("Нет подключения к серверу.");
}
