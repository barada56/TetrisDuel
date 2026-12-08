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
    public sealed record Played(InputDto[] Inputs, int UpToTick, bool GameOver);

    /// <summary>Играет жёсткими сбросами до конца партии (быстрый способ проиграть).</summary>
    public static Played PlayUntilGameOver(ulong seed, GameSettings settings, int maxTicks = 5000)
    {
        var game = new GameState(seed, settings);
        for (int t = 0; t < maxTicks && !game.IsGameOver; t++)
            game.Tick(PlayerAction.HardDrop);
        return new Played(ToDtos(game.Inputs), game.TickCount, game.IsGameOver);
    }

    /// <summary>Играет «осторожно» заданное число тиков: без жёстких сбросов и без поражения.</summary>
    public static Played Idle(ulong seed, GameSettings settings, int ticks)
    {
        var game = new GameState(seed, settings);
        for (int t = 0; t < ticks; t++) game.Tick();
        return new Played(ToDtos(game.Inputs), game.TickCount, game.IsGameOver);
    }

    public static InputDto[] ToDtos(IEnumerable<InputEvent> inputs)
        => inputs.Select(i => new InputDto(i.Tick, (int)i.Action)).ToArray();
}
