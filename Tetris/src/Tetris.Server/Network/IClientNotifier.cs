using Tetris.Contracts;

namespace Tetris.Server.Network;

/// <summary>
/// Всё, что сервер отправляет клиентам по своей инициативе. Интерфейс отделяет игровую логику от SignalR:
/// логика проверяется тестами с подменой, а в работе используется SignalRClientNotifier.
/// </summary>
public interface IClientNotifier
{
    /// <summary>Всем вошедшим игрокам: появилось лобби.</summary>
    Task LobbyAddedAsync(LobbyInfo lobby);

    /// <summary>Всем вошедшим игрокам: лобби исчезло (кто-то зашёл, отменил или отключился).</summary>
    Task LobbyRemovedAsync(Guid lobbyId);

    Task MatchStartedAsync(string connectionId, MatchStartedDto dto);

    Task OpponentInputsAsync(string connectionId, OpponentInputsDto dto);

    Task MatchEndedAsync(string connectionId, MatchEndedDto dto);
}
