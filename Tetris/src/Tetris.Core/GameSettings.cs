namespace Tetris.Core;

/// <summary>
/// Параметры партии, которые хост выбирает при создании лобби.
/// Входят в состав того, что нужно для воспроизведения игры: seed + настройки + вводы.
/// </summary>
/// <param name="LinesPerLevel">Сколько линий нужно для повышения уровня (скорость ускорения): 5, 10 или 15.</param>
/// <param name="StartLevel">Стартовый уровень, от 1 до 10.</param>
public readonly record struct GameSettings(int LinesPerLevel, int StartLevel)
{
    public const int MinStartLevel = 1;
    public const int MaxStartLevel = 10;

    public static readonly IReadOnlyList<int> AllowedLinesPerLevel = new[] { 5, 10, 15 };

    public static GameSettings Default => new(LinesPerLevel: 10, StartLevel: 1);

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

        error = string.Empty;
        return true;
    }
}
