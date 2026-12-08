using Microsoft.AspNetCore.SignalR;
using Tetris.Contracts;
using Tetris.Core;

namespace Tetris.Server.Network;

/// <summary>
/// Точка входа для клиентов (SignalR, JSON). Хаб тонкий: проверки и логика — в GameService.
/// Первым вызовом клиент обязан выполнить Login, остальные методы до этого возвращают not_logged_in.
/// </summary>
public sealed class GameHub : Hub
{
    public const string PlayersGroup = "players";

    private readonly GameService _game;

    public GameHub(GameService game) => _game = game;

    public async Task<LoginResult> Login(string nick)
    {
        var result = _game.Login(Context.ConnectionId, nick);
        if (result.Ok)
            await Groups.AddToGroupAsync(Context.ConnectionId, PlayersGroup);
        return result;
    }

    public Task<CommandResult> CreateLobby(GameSettings settings)
        => _game.CreateLobbyAsync(Context.ConnectionId, settings);

    public Task<CommandResult> CancelLobby()
        => _game.CancelLobbyAsync(Context.ConnectionId);

    public Task<CommandResult> JoinLobby(Guid lobbyId)
        => _game.JoinLobbyAsync(Context.ConnectionId, lobbyId);

    public Task<CommandResult> SendInputs(Guid matchId, int upToTick, InputDto[] inputs)
        => _game.SendInputsAsync(Context.ConnectionId, matchId, upToTick, inputs);

    public Task<CommandResult> LeaveMatch(Guid matchId)
        => _game.LeaveMatchAsync(Context.ConnectionId, matchId);

    public async Task<LeaderboardEntry[]> GetLeaderboard(int count)
        => (await _game.GetLeaderboardAsync(count)).ToArray();

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await _game.DisconnectedAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
