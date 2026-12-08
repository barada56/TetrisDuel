using System.Text.Json;
using Microsoft.Extensions.Logging;
using Tetris.Contracts;

namespace Tetris.Server.Stats;

/// <summary>
/// Статистика в JSON-файле: достаточно для таблицы лидеров небольшого сервера.
/// Данные держатся в памяти, при каждом изменении файл записывается атомарно (временный файл + подмена).
/// Поврежденный файл не роняет сервер: он переименовывается в .bad, и статистика начинается заново.
/// </summary>
public sealed class JsonFileStatsRepository : IStatsRepository
{
    private sealed class PlayerStats
    {
        public string Nick { get; set; } = "";
        public int Wins { get; set; }
        public int Losses { get; set; }
        public int Draws { get; set; }
    }

    private sealed class FileModel
    {
        public Dictionary<string, PlayerStats> Players { get; set; } = new();
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly ILogger? _logger;
    private readonly object _sync = new();
    private readonly Dictionary<string, PlayerStats> _players = new(StringComparer.OrdinalIgnoreCase);

    public JsonFileStatsRepository(string path, ILogger? logger = null)
    {
        _path = path;
        _logger = logger;
        Load();
    }

    public Task RecordAsync(MatchRecord match)
    {
        lock (_sync)
        {
            var a = Get(match.PlayerA);
            var b = Get(match.PlayerB);

            if (match.Winner == null)
            {
                a.Draws++;
                b.Draws++;
            }
            else
            {
                var winner = string.Equals(match.Winner, match.PlayerA, StringComparison.OrdinalIgnoreCase) ? a : b;
                var loser = winner == a ? b : a;
                winner.Wins++;
                loser.Losses++;
            }

            Save();
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int count)
    {
        lock (_sync)
        {
            IReadOnlyList<LeaderboardEntry> top = _players.Values
                .OrderByDescending(p => p.Wins)
                .ThenBy(p => p.Losses)
                .ThenBy(p => p.Nick, StringComparer.OrdinalIgnoreCase)
                .Take(Math.Max(0, count))
                .Select(p => new LeaderboardEntry(p.Nick, p.Wins, p.Losses, p.Draws))
                .ToList();
            return Task.FromResult(top);
        }
    }

    private PlayerStats Get(string nick)
    {
        if (!_players.TryGetValue(nick, out var stats))
        {
            stats = new PlayerStats { Nick = nick };
            _players[nick] = stats;
        }
        return stats;
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;

        try
        {
            var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(_path), JsonOptions);
            foreach (var pair in model?.Players ?? new())
                _players[pair.Key] = pair.Value;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger?.LogError(ex, "Файл статистики {Path} повреждён, статистика начинается заново", _path);
            try { File.Move(_path, _path + ".bad", overwrite: true); } catch (Exception) { /* не критично */ }
            _players.Clear();
        }
    }

    private void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(_path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new FileModel { Players = new(_players) }, JsonOptions));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Статистика не должна ломать игру: в памяти она остаётся, а файл запишется при следующем матче.
            _logger?.LogError(ex, "Не удалось сохранить статистику в {Path}", _path);
        }
    }
}
