using Tetris.Contracts;
using Tetris.Core;

namespace Tetris.Client.Net;

/// <summary>
/// Подключение к серверу. Окна работают только с этим интерфейсом и ничего не знают про SignalR.
/// События приходят из фоновых потоков — окна сами переносят их в поток интерфейса.
/// </summary>
public interface IGameConnection : IAsyncDisposable
{
    event Action<LobbyInfo>? LobbyAdded;
    event Action<Guid>? LobbyRemoved;
    event Action<MatchStartedDto>? MatchStarted;
    event Action<OpponentInputsDto>? OpponentInputs;
    event Action<MatchEndedDto>? MatchEnded;

    /// <summary>Соединение потеряно или закрыто сервером.</summary>
    event Action<string>? ConnectionLost;

    Task ConnectAsync(Uri serverUri, CancellationToken cancellation);

    Task<LoginResult> LoginAsync(string nickname);

    Task<CommandResult> CreateLobbyAsync(GameSettings settings);

    Task<CommandResult> CancelLobbyAsync();

    Task<CommandResult> JoinLobbyAsync(Guid lobbyId);

    Task<CommandResult> SendInputsAsync(Guid matchId, int upToTick, InputDto[] inputs);

    Task<CommandResult> LeaveMatchAsync(Guid matchId);
}
