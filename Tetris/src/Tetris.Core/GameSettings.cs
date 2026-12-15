namespace Tetris.Core;

/// <summary>
/// Параметры партии, которые хост выбирает при создании лобби.
/// Входят в состав того, что нужно для воспроизведения игры: seed + настройки + вводы.
/// </summary>
/// <param name="LinesPerLevel">Сколько линий нужно для повышения уровня (скорость ускорения): 5, 10 или 15.</param>
/// <param name="StartLevel">Стартовый уровень, от 1 до 10.</param>
/// <param name="TimeLimitSeconds">
/// Длительность партии в секундах: 60, 120, 180 или 300. 0 — без ограничения (одиночная игра).
/// В дуэли ограничение обязательно: когда время вышло, партия заканчивается, и побеждает тот, у кого больше очков.
/// </param>
public readonly record struct GameSettings(int LinesPerLevel, int StartLevel, int TimeLimitSeconds = 0)
{
    public const int MinStartLevel = 1;
    public const int MaxStartLevel = 10;

    public static readonly IReadOnlyList<int> AllowedLinesPerLevel = new[] { 5, 10, 15 };

    /// <summary>Допустимые длительности дуэли, секунды.</summary>
    public static readonly IReadOnlyList<int> AllowedTimeLimits = new[] { 60, 120, 180, 300 };

    /// <summary>Одиночная игра: без лимита времени.</summary>
    public static GameSettings Default => new(LinesPerLevel: 10, StartLevel: 1);

    /// <summary>Параметры дуэли по умолчанию: две минуты.</summary>
    public static GameSettings DefaultDuel => new(LinesPerLevel: 10, StartLevel: 1, TimeLimitSeconds: 120);

    /// <summary>Проверка значений. Код ошибки не зависит от языка интерфейса.</summary>
    public bool TryValidate(out string error)
    {
        if (!AllowedLinesPerLevel.Contains(LinesPerLevel))
        {
            error = "invalid_lines_per_level";
            return false;
        }

        if (StartLevel < MinStartLevel || StartLevel > MaxStartLevel)
        {
            error = "invalid_start_level";
            return false;
        }

        if (TimeLimitSeconds != 0 && !AllowedTimeLimits.Contains(TimeLimitSeconds))
        {
            error = "invalid_time_limit";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>Проверка параметров для дуэли: лимит времени обязателен, иначе матч мог бы не закончиться.</summary>
    public bool TryValidateForDuel(out string error)
    {
        if (!TryValidate(out error))
            return false;

        if (TimeLimitSeconds == 0)
        {
            error = "invalid_time_limit";
            return false;
        }

        return true;
    }
}
