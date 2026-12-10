using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Formatting.Compact;
using Tetris.Common.Auditing;

namespace Tetris.Logging;

// Логи аудита пишутся в отдельный файл. У всех записей уровень information.
public sealed class SerilogAuditLogger : IAuditLogger, IDisposable
{
    private readonly Serilog.Core.Logger _logger;

    public SerilogAuditLogger(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection("Audit");

        string path = section["Path"] ?? "logs/audit-.json";
        long sizeLimit = long.TryParse(section["FileSizeLimitBytes"], out long size) ? size : 10L * 1024 * 1024; // 10 МБ
        int retained = int.TryParse(section["RetainedFileCountLimit"], out int count) ? count : 30; // 30 файлов

        _logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Async(sink => sink.File(
                new RenderedCompactJsonFormatter(),
                path,
                rollingInterval: RollingInterval.Day, // 1 день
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
