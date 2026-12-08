namespace Tetris.Server.Matches;

/// <summary>Ограничения матча. Значения можно менять в appsettings.json (секция Server:Match).</summary>
public sealed class MatchOptions
{
    public const int TicksPerSecond = 60;

    /// <summary>Обратный отсчёт перед стартом.</summary>
    public int CountdownMs { get; set; } = 3000;

    /// <summary>Насколько клиент может «опережать» серверные часы матча (задержка сети, неточность таймеров).</summary>
    public int AheadToleranceTicks { get; set; } = 180;

    /// <summary>Максимум тиков в одном пакете.</summary>
    public int MaxBatchTicks { get; set; } = 300;

    /// <summary>Максимум вводов в одном пакете.</summary>
    public int MaxInputsPerBatch { get; set; } = 400;

    /// <summary>Максимум вводов на один тик (человек и автоповтор столько не нажмут).</summary>
    public int MaxInputsPerTick { get; set; } = 6;

    /// <summary>Сколько секунд можно молчать, прежде чем игроку засчитают поражение.</summary>
    public int SilenceTimeoutSeconds { get; set; } = 5;

    /// <summary>Сколько некорректных пакетов допускается до дисквалификации.</summary>
    public int MaxViolations { get; set; } = 5;
}
