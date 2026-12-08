using System.Text;

namespace Tetris.LogWatcher;

public sealed record AlertMail(string Subject, string Body);

/// <summary>
/// Собирает события в одно письмо: при лавине ошибок почтовый ящик не засыпается сообщениями.
/// Письмо готово к отправке, когда с первого накопленного события прошло заданное время.
/// </summary>
public sealed class AlertBatcher
{
    private const int MaxBuffered = 1000;

    private readonly List<LogEvent> _events = new();
    private DateTimeOffset _firstAt;

    public int Count => _events.Count;

    public void Add(LogEvent logEvent, DateTimeOffset now)
    {
        if (_events.Count == 0) _firstAt = now;
        if (_events.Count >= MaxBuffered) _events.RemoveAt(0);   // не копим бесконечно, если почта недоступна
        _events.Add(logEvent);
    }

    public bool IsDue(DateTimeOffset now, TimeSpan throttle)
        => _events.Count > 0 && now - _firstAt >= throttle;

    public void Clear() => _events.Clear();

    public AlertMail? Build(int maxEventsInBody)
    {
        if (_events.Count == 0) return null;

        int fatal = _events.Count(e => e.Level.Equals("Fatal", StringComparison.OrdinalIgnoreCase));
        string sources = string.Join(", ", _events.Select(e => SourceName(e.File)).Distinct());
        string subject = $"[Tetris] Ошибки в логах: {_events.Count}" + (fatal > 0 ? $" (критических: {fatal})" : "") + $" — {sources}";

        var body = new StringBuilder();
        body.AppendLine($"Событий: {_events.Count}. Источники: {sources}.");
        body.AppendLine();

        foreach (var e in _events.Take(maxEventsInBody))
        {
            body.AppendLine($"[{e.Time}] {e.Level.ToUpperInvariant()} ({SourceName(e.File)}): {e.Message}");
            if (!string.IsNullOrEmpty(e.Exception))
            {
                string exception = e.Exception.Length > 800 ? e.Exception[..800] + "…" : e.Exception;
                body.AppendLine(exception);
            }
            body.AppendLine();
        }

        if (_events.Count > maxEventsInBody)
            body.AppendLine($"…и ещё {_events.Count - maxEventsInBody} событий, смотрите лог-файл.");

        return new AlertMail(subject, body.ToString());
    }

    // «server-20261202_001.json» -> «server»
    private static string SourceName(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        int dash = name.IndexOf('-');
        return dash > 0 ? name[..dash] : name;
    }
}
