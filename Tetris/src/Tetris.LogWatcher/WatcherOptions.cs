namespace Tetris.LogWatcher;

/// <summary>Настройки SMTP-сервера для отправки уведомлений.</summary>
public sealed class SmtpOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;
    public bool EnableSsl { get; set; }
    public string? User { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "tetris-logwatcher@localhost";
    public List<string> To { get; set; } = new();
}

/// <summary>Настройки наблюдателя (файл logwatcher.json).</summary>
public sealed class WatcherOptions
{
    /// <summary>Маски лог-файлов, например "logs/server-*.json". Сжатые .gz не читаются.</summary>
    public List<string> Files { get; set; } = new() { "logs/server-*.json", "logs/client-*.json" };

    /// <summary>Уровни событий, о которых нужно уведомлять.</summary>
    public List<string> Levels { get; set; } = new() { "Error", "Fatal" };

    public int PollIntervalMs { get; set; } = 1000;

    /// <summary>События собираются в одно письмо: оно уходит через столько секунд после первой ошибки.</summary>
    public int ThrottleSeconds { get; set; } = 60;

    public int MaxEventsPerMail { get; set; } = 20;

    /// <summary>Читать ли файлы, существовавшие при запуске, с начала (иначе — только новые записи).</summary>
    public bool ReadFromStart { get; set; }

    public SmtpOptions Smtp { get; set; } = new();
}
