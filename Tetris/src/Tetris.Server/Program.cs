using Serilog;
using Tetris.Common.Auditing;
using Tetris.Logging;
using Tetris.Server;

// Логирование настраивается из appsettings.json (уровни, файлы, ротация, формат).
LoggingSetup.Initialize();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    // Аудит пишется в отдельный файл (секция Audit в appsettings.json).
    builder.Services.AddSingleton<IAuditLogger>(_ => new SerilogAuditLogger(builder.Configuration));
    builder.Services.AddTetrisServer(builder.Configuration);

    var app = builder.Build();
    app.MapTetrisServer();
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Сервер аварийно остановлен");
    throw;
}
finally
{
    LoggingSetup.Shutdown();
}
