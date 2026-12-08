using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Tetris.Server;

/// <summary>Фоновая задача: дважды в секунду проверяет, не замолчал ли кто-то из игроков.</summary>
public sealed class MatchWatchdog : BackgroundService
{
    private readonly GameService _game;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    public MatchWatchdog(GameService game, TimeProvider time, ILoggerFactory loggerFactory)
    {
        _game = game;
        _time = time;
        _log = loggerFactory.CreateLogger("Tetris.Server.Match");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500), _time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await _game.TickAsync();
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Ошибка при проверке таймаутов матчей");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Нормальная остановка сервера.
        }
    }
}
