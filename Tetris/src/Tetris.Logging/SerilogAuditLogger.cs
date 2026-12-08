using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Formatting.Compact;
using Tetris.Common.Auditing;

namespace Tetris.Logging;

/// <summary>
/// Журнал аудита в отдельном JSON-файле. Это независимый логгер Serilog со своим файлом,
/// поэтому записи аудита не смешиваются с обычными логами и не зависят от их уровня.
/// Параметры (путь, размер файла, число хранимых файлов) берутся из секции «Audit» в appsettings.json.
/// Каждая запись содержит время, пользователя, действие и признак успешности.
/// </summary>
public sealed class SerilogAuditLogger : IAuditLogger, IDisposable
{
    private readonly Serilog.Core.Logger _logger;

    public SerilogAuditLogger(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection("Audit");

        string path = section["Path"] ?? "logs/audit-.json";
        long sizeLimit = long.TryParse(section["FileSizeLimitBytes"], out long size) ? size : 10L * 1024 * 1024;
        int retained = int.TryParse(section["RetainedFileCountLimit"], out int count) ? count : 30;

        _logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Async(sink => sink.File(
                new RenderedCompactJsonFormatter(),
                path,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: sizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: retained,
                hooks: GzipRollHooks.Instance))
            .CreateLogger();
    }

    public void Record(string user, string action, bool success, string? details = null)
        => _logger.Information("Аудит: {User} {Action} успешно={Success} {Details}", user, action, success, details);

    public void Dispose() => _logger.Dispose();
}
