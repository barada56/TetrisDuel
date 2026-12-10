using System.Windows;
using Serilog;
using Tetris.Client.Input;
using Tetris.Client.Localization;
using Tetris.Client.Themes;
using Tetris.Common.Settings;
using Tetris.Logging;

namespace Tetris.Client;

public partial class App : Application
{
    private static ILogger AppLog => Log.ForContext("SourceContext", "Tetris.Client.App");
    private static ILogger SettingsLog => Log.ForContext("SourceContext", "Tetris.Client.Settings");

    protected override void OnStartup(StartupEventArgs e)
    {
        LoggingSetup.Initialize();
        AppLog.Information("Приложение запущено, версия {Version}", typeof(App).Assembly.GetName().Version);

        // Необработанные исключения пишем в лог уровнем Fatal (CRITICAL) и сразу сбрасываем буфер на диск.
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Fatal(args.Exception, "Необработанное исключение в потоке интерфейса");
            LoggingSetup.Shutdown();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Fatal(args.ExceptionObject as Exception, "Необработанное исключение");
            LoggingSetup.Shutdown();
        };

        base.OnStartup(e);

        // Сначала язык системы: если файл настроек повреждён, сообщение об ошибке будет на понятном языке.
        Loc.Apply(LanguageNames.Detect());
        var (settings, store) = LoadSettings();
        Loc.Apply(settings.Language);   // язык из настроек действует на все окна, созданные дальше
        ApplyTheme(settings);

        new MenuWindow(new AppState(settings, store)).Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLog.Information("Приложение закрыто, код выхода {ExitCode}", e.ApplicationExitCode);
        LoggingSetup.Shutdown();
        base.OnExit(e);
    }

    private static (UserSettings Settings, SettingsStore Store) LoadSettings()
    {
        var store = new SettingsStore(SettingsStore.DefaultFilePath, KeyParser.IsKnown);
        SettingsLoadResult result = store.Load();

        switch (result.Status)
        {
            case SettingsLoadStatus.Loaded:
                SettingsLog.Information("Настройки загружены из {Path}, тема {Theme}, язык {Language}",
                    store.FilePath, result.Settings.Theme, result.Settings.Language);
                break;

            case SettingsLoadStatus.CreatedDefault:
                SettingsLog.Information("Файл настроек не найден, создан по умолчанию: {Path}", store.FilePath);
                foreach (string error in result.Errors)
                    SettingsLog.Warning("{Error}", error);
                break;

            default:
                SettingsLog.Warning("Файл настроек {Path} не используется ({Status}): {Errors}",
                    store.FilePath, result.Status, string.Join(" | ", result.Errors));
                MessageBox.Show(
                    Loc.Format("App.SettingsErrorBody", string.Join("\n• ", result.Errors), store.FilePath),
                    Loc.Get("App.SettingsErrorTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                break;
        }

        return (result.Settings, store);
    }

    private static void ApplyTheme(UserSettings settings)
    {
        try
        {
            string applied = ThemeManager.Apply(settings.Theme);
            AppLog.Information("Применена тема {Theme}", applied);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "Не удалось применить тему {Theme}, пробуем тему по умолчанию", settings.Theme);
            ThemeManager.Apply(ThemeNames.Dark);
        }
    }
}
