namespace Tetris.LogWatcher;

/// <summary>Опрашивает лог-файлы и отправляет письмо, когда в них появляются ошибки.</summary>
public sealed class LogWatcherService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly WatcherOptions _options;
    private readonly LogTailer _tailer;
    private readonly IMailSender _sender;
    private readonly TimeProvider _time;
    private readonly Action<string> _log;
    private readonly HashSet<string> _levels;
    private readonly AlertBatcher _batcher = new();
    private DateTimeOffset _nextAttempt = DateTimeOffset.MinValue;

    public LogWatcherService(WatcherOptions options, LogTailer tailer, IMailSender sender, TimeProvider time, Action<string>? log = null)
    {
        _options = options;
        _tailer = tailer;
        _sender = sender;
        _time = time;
        _log = log ?? (_ => { });
        _levels = new HashSet<string>(options.Levels, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Сколько событий ждёт отправки.</summary>
    public int Pending => _batcher.Count;

    /// <summary>Один проход: прочитать новые строки, отобрать ошибки и, если пора, отправить письмо.</summary>
    public async Task PollOnceAsync()
    {
        var now = _time.GetUtcNow();

        foreach (var line in _tailer.ReadNewLines())
        {
            var logEvent = LogEventParser.Parse(line.File, line.Text);
            if (logEvent != null && _levels.Contains(logEvent.Level))
                _batcher.Add(logEvent, now);
        }

        if (!_batcher.IsDue(now, TimeSpan.FromSeconds(_options.ThrottleSeconds)) || now < _nextAttempt)
            return;

        var mail = _batcher.Build(_options.MaxEventsPerMail);
        if (mail == null) return;

        try
        {
            await _sender.SendAsync(mail);
            _log($"Отправлено письмо: {mail.Subject}");
            _batcher.Clear();
        }
        catch (Exception ex)
        {
            // Не теряем события: повторим попытку позже.
            _nextAttempt = now + RetryDelay;
            _log($"Не удалось отправить письмо ({ex.GetType().Name}: {ex.Message}); повтор через {RetryDelay.TotalSeconds:0} с");
        }
    }

    public async Task RunAsync(CancellationToken cancellation)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, _options.PollIntervalMs)), _time);
        try
        {
            do
            {
                try { await PollOnceAsync(); }
                catch (Exception ex) { _log($"Ошибка опроса: {ex.Message}"); }
            }
            while (await timer.WaitForNextTickAsync(cancellation));
        }
        catch (OperationCanceledException)
        {
            // Остановка по Ctrl+C.
        }
    }
}
