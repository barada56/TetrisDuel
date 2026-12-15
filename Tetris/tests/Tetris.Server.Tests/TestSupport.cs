using Tetris.Common.Auditing;
using Tetris.Contracts;
using Tetris.Core;
using Tetris.Server.Network;
using Tetris.Server.Stats;

namespace Tetris.Server.Tests;

/// <summary>Запоминает всё, что сервер хотел отправить клиентам.</summary>
internal sealed class FakeNotifier : IClientNotifier
{
    public List<LobbyInfo> LobbiesAdded { get; } = new();
    public List<Guid> LobbiesRemoved { get; } = new();
    public List<(string Connection, MatchStartedDto Dto)> MatchStarted { get; } = new();
    public List<(string Connection, OpponentInputsDto Dto)> OpponentInputs { get; } = new();
    public List<(string Connection, MatchEndedDto Dto)> MatchEnded { get; } = new();

    public Task LobbyAddedAsync(LobbyInfo lobby) { lock (LobbiesAdded) LobbiesAdded.Add(lobby); return Task.CompletedTask; }
    public Task LobbyRemovedAsync(Guid lobbyId) { lock (LobbiesRemoved) LobbiesRemoved.Add(lobbyId); return Task.CompletedTask; }
    public Task MatchStartedAsync(string c, MatchStartedDto d) { lock (MatchStarted) MatchStarted.Add((c, d)); return Task.CompletedTask; }
    public Task OpponentInputsAsync(string c, OpponentInputsDto d) { lock (OpponentInputs) OpponentInputs.Add((c, d)); return Task.CompletedTask; }
    public Task MatchEndedAsync(string c, MatchEndedDto d) { lock (MatchEnded) MatchEnded.Add((c, d)); return Task.CompletedTask; }
}

internal sealed class FakeAudit : IAuditLogger
{
    public List<(string User, string Action, bool Success, string? Details)> Entries { get; } = new();

    public void Record(string user, string action, bool success, string? details = null)
    {
        lock (Entries) Entries.Add((user, action, success, details));
    }

    public bool Has(string user, string action, bool success)
    {
        lock (Entries) return Entries.Any(e => e.User == user && e.Action == action && e.Success == success);
    }
}

internal sealed class InMemoryStats : IStatsRepository
{
    public List<MatchRecord> Matches { get; } = new();

    public Task RecordAsync(MatchRecord match) { lock (Matches) Matches.Add(match); return Task.CompletedTask; }

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int count)
        => Task.FromResult<IReadOnlyList<LeaderboardEntry>>(Array.Empty<LeaderboardEntry>());
}

/// <summary>Время, которым управляет тест.</summary>
internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Игра «вживую»: даёт вводы и номера тиков так, как их отправил бы настоящий клиент.</summary>
internal static class Player
{
    public sealed record Played(InputDto[] Inputs, int UpToTick, bool GameOver, long Score, int Lines);

    /// <summary>Играет по сценарию, пока партия не закончится или не выполнится условие остановки.</summary>
    public static Played Play(ulong seed, GameSettings settings, Func<GameState, int, PlayerAction[]> script,
        Func<GameState, bool>? stopWhen = null, int maxTicks = 20000)
    {
        var game = new GameState(seed, settings);
        for (int t = 0; t < maxTicks && !game.IsFinished; t++)
        {
            game.Tick(script(game, t));
            if (stopWhen != null && stopWhen(game)) break;
        }
        return new Played(ToDtos(game.Inputs), game.TickCount, game.IsGameOver, game.Score, game.Lines);
    }

    /// <summary>Роняет каждую фигуру на каждом тике: быстро заполняет поле и проигрывает с небольшим счётом.</summary>
    public static Played PlayUntilGameOver(ulong seed, GameSettings settings, int maxTicks = 5000)
        => Play(seed, settings, (_, _) => new[] { PlayerAction.HardDrop }, null, maxTicks);

    /// <summary>Ничего не нажимает: фигуры сами падают, очков нет.</summary>
    public static Played Idle(ulong seed, GameSettings settings, int ticks)
        => Play(seed, settings, (_, _) => Array.Empty<PlayerAction>(), null, ticks);

    /// <summary>
    /// «Аккуратная» игра: фигуры раскладываются по всей ширине поля, поэтому поле заполняется медленнее
    /// и очков больше. Останавливается, когда счёт превысил <paramref name="untilScoreAbove"/>.
    /// </summary>
    public static Played Spread(ulong seed, GameSettings settings, long untilScoreAbove = long.MaxValue, int maxTicks = 20000)
    {
        int piece = -1, step = 0;
        return Play(seed, settings, (game, _) =>
        {
            if (game.PiecesLocked != piece) { piece = game.PiecesLocked; step = 0; }

            PlayerAction[] actions = step switch
            {
                < 3 when piece % 3 == 0 => new[] { PlayerAction.MoveLeft },
                < 3 when piece % 3 == 1 => new[] { PlayerAction.MoveRight },
                3 => new[] { PlayerAction.HardDrop },
                _ => Array.Empty<PlayerAction>(),
            };
            step++;
            return actions;
        }, game => game.Score > untilScoreAbove, maxTicks);
    }

    public static InputDto[] ToDtos(IEnumerable<InputEvent> inputs)
        => inputs.Select(i => new InputDto(i.Tick, (int)i.Action)).ToArray();
}
