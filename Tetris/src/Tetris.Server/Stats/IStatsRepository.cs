using Tetris.Contracts;

namespace Tetris.Server.Stats;

/// <summary>Результат сыгранного матча для статистики. Winner = null — ничья.</summary>
public sealed record MatchRecord(string PlayerA, string PlayerB, string? Winner);

/// <summary>Хранилище статистики побед и поражений (паттерн Repository: сервис не знает, где лежат данные).</summary>
public interface IStatsRepository
{
    Task RecordAsync(MatchRecord match);

    Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int count);
}
