using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Formatting.Compact;

namespace Tetris.Logging;

// Инициализация логгеров для клиента и сервера
// Параметры логгера Serilog берутся из appconfig.json при запуске программы
// Также файл конфигурации проверяется в режиме runtime, чтобы можно было менять уровни логирования без пересборки проекта
public static class LoggingSetup
{
    // Ссылка на конфиг записывается в поле, чтобы наблюдение за файлом конфигурации не прекратилось при сборке мусора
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
                configurationError = ex;
                // При ошибке в конфиге применяются значения по умолчанию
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

    // При завершении программы буфер сбрасывается в файл и закрывается поток
    public static void Shutdown() => Log.CloseAndFlush();

    private static LoggerConfiguration CreateFallbackConfiguration() => new LoggerConfiguration()
        .MinimumLevel.Information()
        .WriteTo.File(new CompactJsonFormatter(), "logs/app-.json", rollingInterval: RollingInterval.Day);
}
