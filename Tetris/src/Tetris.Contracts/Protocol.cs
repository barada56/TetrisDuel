using System.Text.Json.Serialization;
using Tetris.Core;

namespace Tetris.Contracts;

// ======================================================================
// Протокол обмена клиент <-> сервер (SignalR, сообщения в JSON).
// Общая библиотека: на неё ссылаются и клиент, и сервер, поэтому форматы не могут разойтись.
// Передаются только необходимые данные: поле, счёт и т.п. по сети не ходят —
// их каждая сторона получает сама, проигрывая одни и те же вводы (см. BatchSimulator).
// ======================================================================

/// <summary>Версия протокола; увеличивается при несовместимых изменениях.</summary>
public static class ProtocolInfo
{
    public const int Version = 1;
    public const string HubPath = "/game";
}

/// <summary>Методы хаба, которые вызывает клиент.</summary>
public static class HubMethods
{
    public const string Login = "Login";
    public const string CreateLobby = "CreateLobby";
    public const string CancelLobby = "CancelLobby";
    public const string JoinLobby = "JoinLobby";
    public const string SendInputs = "SendInputs";
    public const string LeaveMatch = "LeaveMatch";
    public const string GetLeaderboard = "GetLeaderboard";
}

/// <summary>События, которые сервер присылает клиентам.</summary>
public static class HubEvents
{
    public const string LobbyAdded = "LobbyAdded";
    public const string LobbyRemoved = "LobbyRemoved";
    public const string MatchStarted = "MatchStarted";
    public const string OpponentInputs = "OpponentInputs";
    public const string MatchEnded = "MatchEnded";
}

/// <summary>
/// Коды ошибок. Сервер возвращает именно коды, а не тексты: сообщения для пользователя
/// формирует клиент (в том числе на нужном языке).
/// </summary>
public static class ErrorCodes
{
    public const string NotLoggedIn = "not_logged_in";
    public const string AlreadyLoggedIn = "already_logged_in";
    public const string InvalidNickname = "invalid_nickname";
    public const string NicknameTaken = "nickname_taken";
    public const string InvalidSettings = "invalid_settings";
    public const string InvalidState = "invalid_state";
    public const string LobbyNotFound = "lobby_not_found";
    public const string OwnLobby = "own_lobby";
    public const string NoLobby = "no_lobby";
    public const string MatchNotFound = "match_not_found";
    public const string MatchFinished = "match_finished";
    public const string InvalidBatch = "invalid_batch";
    public const string TickNotIncreasing = "tick_not_increasing";
    public const string TickTooFarAhead = "tick_too_far_ahead";
    public const string BatchTooLarge = "batch_too_large";
    public const string TooManyInputs = "too_many_inputs";
    public const string InvalidInput = "invalid_input";
}

/// <summary>Причины окончания матча.</summary>
public static class EndReasons
{
    /// <summary>Победа по очкам: один игрок заполнил поле, а у другого уже больше очков.</summary>
    public const string GameOver = "game_over";

    /// <summary>Время партии вышло, победил игрок с большим счётом.</summary>
    public const string TimeUp = "time_up";
    public const string Disconnected = "disconnected";
    public const string Surrender = "surrender";
    public const string Timeout = "timeout";
    public const string ProtocolViolation = "protocol_violation";
}

/// <summary>Результат команды клиента.</summary>
public sealed record CommandResult(bool Ok, string? Error = null)
{
    public static CommandResult Success { get; } = new(true);

    public static CommandResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>Результат входа. При успехе сразу содержит текущий список лобби.</summary>
public sealed record LoginResult(bool Ok, string? Error, string[] Details, LobbyInfo[] Lobbies);

/// <summary>Незаполненное лобби в списке: кто ждёт и с какими параметрами игры.</summary>
public sealed record LobbyInfo(Guid Id, string HostName, GameSettings Settings);

/// <summary>Один ввод игрока. Короткие имена полей — чтобы пакеты оставались маленькими.</summary>
public sealed record InputDto(
    [property: JsonPropertyName("t")] int Tick,
    [property: JsonPropertyName("a")] int Action);

/// <summary>Матч начался: всё, что нужно для воспроизведения игры (seed и настройки), и соперник.</summary>
public sealed record MatchStartedDto(Guid MatchId, ulong Seed, GameSettings Settings, string Opponent, int CountdownMs);

/// <summary>Вводы соперника: «до тика UpToTick (не включая) он нажимал вот это».</summary>
public sealed record OpponentInputsDto(Guid MatchId, int UpToTick, InputDto[] Inputs);

/// <summary>Итог игрока в матче (по партии, которую проверил сервер).</summary>
public sealed record PlayerResult(string Nick, long Score, int Lines);

/// <summary>Матч закончен. Winner = null означает ничью. Players — итоговые очки и линии обоих игроков.</summary>
public sealed record MatchEndedDto(Guid MatchId, string? Winner, string Reason, PlayerResult[] Players);

/// <summary>Строка таблицы лидеров.</summary>
public sealed record LeaderboardEntry(string Nick, int Wins, int Losses, int Draws);
