using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Formatting.Compact;

namespace Tetris.Logging;

/// <summary>
/// Единая настройка логирования для клиента и (в будущем) сервера.
/// Всё поведение — уровни, файлы, ротация, формат — задаётся в appsettings.json
/// (секция «Serilog»), поэтому менять его можно без перекомпиляции.
/// Файл отслеживается: уровни логирования меняются прямо во время работы программы.
/// Любой параметр можно переопределить переменной окружения с префиксом TETRIS_,
/// например TETRIS_Serilog__MinimumLevel__Default=Debug.
/// </summary>
public static class LoggingSetup
{
    // Держим ссылку, чтобы наблюдение за файлом конфигурации не прекратилось при сборке мусора.
    private static IConfigurationRoot? _configuration;

    public static void Initialize(string? baseDirectory = null)
    {
        _configuration = new ConfigurationBuilder()
            .SetBasePath(baseDirectory ?? AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .AddEnvironmentVariables(prefix: "TETRIS_")
            .Build();

        Exception? configurationError = null;
        LoggerConfiguration loggerConfiguration;

        if (_configuration.GetSection("Serilog").Exists())
        {
            try
            {
                loggerConfiguration = new LoggerConfiguration().ReadFrom.Configuration(_configuration);
            }
            catch (Exception ex)
            {
                // Ошибка в конфигурации не должна ронять программу: работаем с настройками по умолчанию.
                configurationError = ex;
                loggerConfiguration = CreateFallbackConfiguration();
            }
        }
        else
        {
            loggerConfiguration = CreateFallbackConfiguration();
        }

        Log.Logger = loggerConfiguration.Enrich.FromLogContext().CreateLogger();

        if (configurationError != null)
            Log.Error(configurationError, "Конфигурация логирования некорректна, используются параметры по умолчанию");
    }

    /// <summary>Дописывает буфер и закрывает файлы. Вызывать при завершении программы.</summary>
    public static void Shutdown() => Log.CloseAndFlush();

    private static LoggerConfiguration CreateFallbackConfiguration() => new LoggerConfiguration()
        .MinimumLevel.Information()
        .WriteTo.File(new CompactJsonFormatter(), "logs/app-.json", rollingInterval: RollingInterval.Day);
}
