using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Tetris.Common.Auditing;
using Tetris.Contracts;
using Tetris.Server.Matches;
using Tetris.Server.Network;
using Tetris.Server.Stats;

namespace Tetris.Server;

/// <summary>Сборка сервера: регистрация сервисов и маршрутов. Используется и в Program.cs, и в тестах.</summary>
public static class ServerComposition
{
    public static IServiceCollection AddTetrisServer(this IServiceCollection services, IConfiguration configuration)
    {
        var matchOptions = new MatchOptions();
        configuration.GetSection("Server:Match").Bind(matchOptions);
        services.AddSingleton(matchOptions);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAuditLogger>(NullAuditLogger.Instance);

        string statsFile = configuration["Server:StatsFile"] ?? "data/stats.json";
        services.AddSingleton<IStatsRepository>(sp =>
            new JsonFileStatsRepository(statsFile, sp.GetRequiredService<ILoggerFactory>().CreateLogger("Tetris.Server.Stats")));

        services.AddSingleton<IClientNotifier, SignalRClientNotifier>();
        services.AddSingleton<GameService>();
        services.AddHostedService<MatchWatchdog>();

        services.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = 64 * 1024;   // пакеты вводов маленькие; больше — заведомо ошибка
            options.EnableDetailedErrors = false;
            options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
        });

        return services;
    }

    public static WebApplication MapTetrisServer(this WebApplication app)
    {
        app.MapHub<GameHub>(ProtocolInfo.HubPath);

        app.MapGet("/health", () => Results.Ok(new { status = "ok", protocol = ProtocolInfo.Version }));

        app.MapGet("/api/leaderboard", async (IStatsRepository stats, int? top) =>
            Results.Ok(await stats.GetTopAsync(Math.Clamp(top ?? 20, 1, 100))));

        return app;
    }
}
