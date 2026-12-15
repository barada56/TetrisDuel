using Microsoft.Extensions.Logging;
using Tetris.Common.Auditing;
using Tetris.Common.Validation;
using Tetris.Contracts;
using Tetris.Core;
using Tetris.Server.Lobby;
using Tetris.Server.Matches;
using Tetris.Server.Network;
using Tetris.Server.Players;
using Tetris.Server.Stats;

namespace Tetris.Server;

/// <summary>
/// Вся игровая логика сервера: вход, лобби, матчи. Хаб SignalR только вызывает методы этого класса.
/// Состояние изменяется под одной блокировкой, а сообщения клиентам отправляются уже после неё
/// («исходящая очередь»), чтобы медленный клиент не тормозил остальных.
/// </summary>
public sealed class GameService
{
    private readonly object _sync = new();
    private readonly PlayerRegistry _players = new();
    private readonly LobbyService _lobbies = new();
    private readonly Dictionary<Guid, MatchSession> _matches = new();

    private readonly IClientNotifier _notifier;
    private readonly IStatsRepository _stats;
    private readonly IAuditLogger _audit;
    private readonly TimeProvider _time;
    private readonly MatchOptions _options;

    // Отдельные «модули» логирования: у каждого свой уровень в appsettings.json.
    private readonly ILogger _authLog;
    private readonly ILogger _lobbyLog;
    private readonly ILogger _matchLog;

    public GameService(IClientNotifier notifier, IStatsRepository stats, IAuditLogger audit,
        TimeProvider time, MatchOptions options, ILoggerFactory loggerFactory)
    {
        _notifier = notifier;
        _stats = stats;
        _audit = audit;
        _time = time;
        _options = options;
        _authLog = loggerFactory.CreateLogger("Tetris.Server.Auth");
        _lobbyLog = loggerFactory.CreateLogger("Tetris.Server.Lobby");
        _matchLog = loggerFactory.CreateLogger("Tetris.Server.Match");
    }

    // ================================================================== вход

    public LoginResult Login(string connectionId, string? nick)
    {
        lock (_sync)
        {
            string who = Sanitize(nick);

            if (_players.Get(connectionId) != null)
                return LoginFailed(who, ErrorCodes.AlreadyLoggedIn, Array.Empty<string>());

            var validation = NicknameValidator.Validate(nick);
            if (!validation.IsValid)
                return LoginFailed(who, ErrorCodes.InvalidNickname, validation.Errors.ToArray());

            if (!_players.TryAdd(connectionId, nick!, out _))
                return LoginFailed(who, ErrorCodes.NicknameTaken, Array.Empty<string>());

            _authLog.LogInformation("Игрок {Nick} вошёл, онлайн: {Online}", nick, _players.Count);
            _audit.Record(nick!, "login", true);
            return new LoginResult(true, null, Array.Empty<string>(), LobbyList());
        }
    }

    private LoginResult LoginFailed(string who, string error, string[] details)
    {
        _authLog.LogWarning("Вход отклонён для {Nick}: {Error}", who, error);
        _audit.Record(who, "login", false, error);
        return new LoginResult(false, error, details, Array.Empty<LobbyInfo>());
    }

    // ================================================================== лобби

    public async Task<CommandResult> CreateLobbyAsync(string connectionId, GameSettings settings)
    {
        var outbox = new List<Func<Task>>();
        CommandResult result;

        lock (_sync)
        {
            var player = _players.Get(connectionId);
            if (player == null) return CommandResult.Fail(ErrorCodes.NotLoggedIn);

            if (!settings.TryValidateForDuel(out _))
            {
                _audit.Record(player.Nick, "lobby_created", false, ErrorCodes.InvalidSettings);
                return CommandResult.Fail(ErrorCodes.InvalidSettings);
            }

            var lobby = player.State == PlayerState.Browsing ? _lobbies.Create(player, settings, _time.GetUtcNow()) : null;
            if (lobby == null)
            {
                _audit.Record(player.Nick, "lobby_created", false, ErrorCodes.InvalidState);
                return CommandResult.Fail(ErrorCodes.InvalidState);
            }

            player.State = PlayerState.Hosting;
            _lobbyLog.LogInformation("Лобби {LobbyId} создано игроком {Nick} ({Settings})", lobby.Id, player.Nick, settings);
            _audit.Record(player.Nick, "lobby_created", true, lobby.Id.ToString());

            var info = ToInfo(lobby);
            outbox.Add(() => _notifier.LobbyAddedAsync(info));
            result = CommandResult.Success;
        }

        await FlushAsync(outbox);
        return result;
    }

    public async Task<CommandResult> CancelLobbyAsync(string connectionId)
    {
        var outbox = new List<Func<Task>>();
        CommandResult result;

        lock (_sync)
        {
            var player = _players.Get(connectionId);
            if (player == null) return CommandResult.Fail(ErrorCodes.NotLoggedIn);

            var lobby = _lobbies.RemoveByHost(connectionId);
            if (lobby == null) return CommandResult.Fail(ErrorCodes.NoLobby);

            player.State = PlayerState.Browsing;
            _lobbyLog.LogInformation("Лобби {LobbyId} отменено игроком {Nick}", lobby.Id, player.Nick);
            _audit.Record(player.Nick, "lobby_cancelled", true, lobby.Id.ToString());
            outbox.Add(() => _notifier.LobbyRemovedAsync(lobby.Id));
            result = CommandResult.Success;
        }

        await FlushAsync(outbox);
        return result;
    }

    public async Task<CommandResult> JoinLobbyAsync(string connectionId, Guid lobbyId)
    {
        var outbox = new List<Func<Task>>();
        CommandResult result;

        lock (_sync)
        {
            var player = _players.Get(connectionId);
            if (player == null) return CommandResult.Fail(ErrorCodes.NotLoggedIn);

            var lobby = _lobbies.Get(lobbyId);
            if (lobby == null)
                return JoinFailed(player, ErrorCodes.LobbyNotFound);   // успели занять или отменили

            if (lobby.Host == player)
                return JoinFailed(player, ErrorCodes.OwnLobby);

            if (player.State != PlayerState.Browsing)
                return JoinFailed(player, ErrorCodes.InvalidState);

            // Лобби удаляется из списка в тот же момент, когда заходит второй игрок.
            _lobbies.Remove(lobby);
            outbox.Add(() => _notifier.LobbyRemovedAsync(lobby.Id));

            var host = lobby.Host;
            host.State = PlayerState.InMatch;
            player.State = PlayerState.InMatch;

            var match = new MatchSession(Guid.NewGuid(), host, player, NewSeed(), lobby.Settings, _time.GetUtcNow(), _options);
            _matches[match.Id] = match;

            _matchLog.LogInformation("Матч {MatchId}: {Host} против {Guest}, seed {Seed}, {Settings}",
                match.Id, host.Nick, player.Nick, match.Seed, match.Settings);
            _audit.Record(player.Nick, "lobby_joined", true, lobby.Id.ToString());
            _audit.Record(host.Nick, "match_started", true, $"opponent={player.Nick}");
            _audit.Record(player.Nick, "match_started", true, $"opponent={host.Nick}");

            outbox.Add(() => _notifier.MatchStartedAsync(host.ConnectionId,
                new MatchStartedDto(match.Id, match.Seed, match.Settings, player.Nick, _options.CountdownMs)));
            outbox.Add(() => _notifier.MatchStartedAsync(player.ConnectionId,
                new MatchStartedDto(match.Id, match.Seed, match.Settings, host.Nick, _options.CountdownMs)));
            result = CommandResult.Success;
        }

        await FlushAsync(outbox);
        return result;
    }

    private CommandResult JoinFailed(PlayerSession player, string error)
    {
        _lobbyLog.LogInformation("Игрок {Nick} не смог войти в лобби: {Error}", player.Nick, error);
        _audit.Record(player.Nick, "lobby_joined", false, error);
        return CommandResult.Fail(error);
    }

    // ================================================================== матч

    public async Task<CommandResult> SendInputsAsync(string connectionId, Guid matchId, int upToTick, InputDto[]? inputs)
    {
        var outbox = new List<Func<Task>>();
        CommandResult result;

        lock (_sync)
        {
            var player = _players.Get(connectionId);
            if (player == null) return CommandResult.Fail(ErrorCodes.NotLoggedIn);

            if (!_matches.TryGetValue(matchId, out var match) || !match.Contains(player))
                return CommandResult.Fail(ErrorCodes.MatchNotFound);

            var submit = match.SubmitInputs(player, upToTick, inputs, _time.GetUtcNow());

            if (!submit.Ok)
            {
                _matchLog.LogWarning("Матч {MatchId}: пакет игрока {Nick} отклонён: {Error}", matchId, player.Nick, submit.Error);
                _audit.Record(player.Nick, "input_rejected", false, submit.Error);
                result = CommandResult.Fail(submit.Error!);
            }
            else
            {
                if (submit.Relay)
                {
                    var opponent = match.OpponentOf(player)!;
                    var dto = new OpponentInputsDto(matchId, upToTick, inputs!);
                    outbox.Add(() => _notifier.OpponentInputsAsync(opponent.ConnectionId, dto));
                }
                result = CommandResult.Success;
            }

            if (match.IsFinished) FinishMatch(match, outbox);
        }

        await FlushAsync(outbox);
        return result;
    }

    public async Task<CommandResult> LeaveMatchAsync(string connectionId, Guid matchId)
    {
        var outbox = new List<Func<Task>>();

        lock (_sync)
        {
            var player = _players.Get(connectionId);
            if (player == null) return CommandResult.Fail(ErrorCodes.NotLoggedIn);

            if (!_matches.TryGetValue(matchId, out var match) || !match.Contains(player))
                return CommandResult.Fail(ErrorCodes.MatchNotFound);

            match.Forfeit(player, EndReasons.Surrender);
            FinishMatch(match, outbox);
        }

        await FlushAsync(outbox);
        return CommandResult.Success;
    }

    /// <summary>Вызывается по таймеру: засчитывает поражение молчащим игрокам.</summary>
    public async Task TickAsync()
    {
        var outbox = new List<Func<Task>>();

        lock (_sync)
        {
            var now = _time.GetUtcNow();
            foreach (var match in _matches.Values.ToList())
            {
                match.CheckTimeouts(now);
                if (match.IsFinished) FinishMatch(match, outbox);
            }
        }

        await FlushAsync(outbox);
    }

    public async Task DisconnectedAsync(string connectionId)
    {
        var outbox = new List<Func<Task>>();

        lock (_sync)
        {
            var player = _players.Remove(connectionId);
            if (player == null) return;

            _authLog.LogInformation("Игрок {Nick} вышел, онлайн: {Online}", player.Nick, _players.Count);
            _audit.Record(player.Nick, "logout", true);

            var lobby = _lobbies.RemoveByHost(connectionId);
            if (lobby != null)
            {
                _lobbyLog.LogInformation("Лобби {LobbyId} удалено: хост {Nick} отключился", lobby.Id, player.Nick);
                outbox.Add(() => _notifier.LobbyRemovedAsync(lobby.Id));
            }

            var match = _matches.Values.FirstOrDefault(m => m.Contains(player));
            if (match != null)
            {
                match.Forfeit(player, EndReasons.Disconnected);
                FinishMatch(match, outbox);
            }
        }

        await FlushAsync(outbox);
    }

    // ================================================================== запросы

    public IReadOnlyList<LobbyInfo> GetLobbies()
    {
        lock (_sync) return LobbyList();
    }

    public Task<IReadOnlyList<LeaderboardEntry>> GetLeaderboardAsync(int count)
        => _stats.GetTopAsync(Math.Clamp(count, 1, 100));

    // ================================================================== внутреннее

    /// <summary>Завершает матч: освобождает игроков, уведомляет их, пишет статистику и аудит. Вызывать под блокировкой.</summary>
    private void FinishMatch(MatchSession match, List<Func<Task>> outbox)
    {
        if (!_matches.Remove(match.Id)) return;

        var outcome = match.Outcome!;
        var dto = new MatchEndedDto(match.Id, outcome.Winner, outcome.Reason, outcome.Players);

        _matchLog.LogInformation("Матч {MatchId} закончен: победитель {Winner}, причина {Reason}, очки {Scores}",
            match.Id, outcome.Winner ?? "(ничья)", outcome.Reason,
            string.Join(", ", outcome.Players.Select(p => $"{p.Nick}={p.Score}")));

        foreach (var player in new[] { match.First, match.Second })
        {
            string result = outcome.Winner == null ? "draw" : outcome.Winner == player.Nick ? "win" : "loss";
            long score = outcome.Players.FirstOrDefault(p => p.Nick == player.Nick)?.Score ?? 0;
            _audit.Record(player.Nick, "match_finished", true, $"result={result}; reason={outcome.Reason}; score={score}");

            // Уведомляем только тех, кто ещё подключён (отключившийся уже удалён из списка игроков).
            if (_players.Get(player.ConnectionId) == player)
            {
                player.State = PlayerState.Browsing;
                string connectionId = player.ConnectionId;
                outbox.Add(() => _notifier.MatchEndedAsync(connectionId, dto));
            }
        }

        var record = new MatchRecord(match.First.Nick, match.Second.Nick, outcome.Winner);
        outbox.Add(() => _stats.RecordAsync(record));
    }

    private LobbyInfo[] LobbyList() => _lobbies.All().Select(ToInfo).ToArray();

    private static LobbyInfo ToInfo(GameLobby lobby) => new(lobby.Id, lobby.Host.Nick, lobby.Settings);

    private static ulong NewSeed() => (ulong)Random.Shared.NextInt64(1, long.MaxValue);

    /// <summary>Ник из запроса попадает в логи: убираем управляющие символы и ограничиваем длину.</summary>
    private static string Sanitize(string? value)
    {
        if (value == null) return "<null>";
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= 32 ? clean : clean[..32] + "…";
    }

    private async Task FlushAsync(List<Func<Task>> outbox)
    {
        foreach (var send in outbox)
        {
            try
            {
                await send();
            }
            catch (Exception ex)
            {
                // Клиент мог отключиться, пока мы отправляли ему сообщение — остальных это не касается.
                _matchLog.LogWarning(ex, "Не удалось отправить сообщение клиенту");
            }
        }
    }
}
