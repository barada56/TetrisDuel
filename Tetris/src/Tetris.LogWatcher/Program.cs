using System.Text.Json;
using Tetris.LogWatcher;

// Наблюдатель за логами: отдельный процесс, который следит за лог-файлами сервера и клиента
// и отправляет письмо, когда в них появляются записи уровня Error или Fatal (CRITICAL).
//
// Запуск:  Tetris.LogWatcher [путь\к\logwatcher.json]
// Пароль SMTP лучше не хранить в файле: задайте переменную окружения TETRIS_WATCHER_SMTP_PASSWORD.

string configPath = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "logwatcher.json");

WatcherOptions options;
if (File.Exists(configPath))
{
    options = JsonSerializer.Deserialize<WatcherOptions>(File.ReadAllText(configPath), new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    }) ?? new WatcherOptions();
}
else
{
    Console.WriteLine($"Файл настроек не найден ({configPath}), используются значения по умолчанию.");
    options = new WatcherOptions();
}

options.Smtp.User = Environment.GetEnvironmentVariable("TETRIS_WATCHER_SMTP_USER") ?? options.Smtp.User;
options.Smtp.Password = Environment.GetEnvironmentVariable("TETRIS_WATCHER_SMTP_PASSWORD") ?? options.Smtp.Password;

if (options.Smtp.To.Count == 0)
{
    Console.Error.WriteLine("В настройках не указан ни один получатель (Smtp.To). Уведомления отправлять некому.");
    return 1;
}

void Log(string message) => Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}");

var service = new LogWatcherService(
    options,
    new LogTailer(options.Files, options.ReadFromStart),
    new SmtpMailSender(options.Smtp),
    TimeProvider.System,
    Log);

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

Log($"Наблюдатель запущен. Следим за: {string.Join(", ", options.Files)}; уровни: {string.Join(", ", options.Levels)}; получатели: {string.Join(", ", options.Smtp.To)}");
await service.RunAsync(cancellation.Token);
Log("Наблюдатель остановлен.");
return 0;
