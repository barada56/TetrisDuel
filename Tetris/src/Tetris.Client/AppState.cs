using Tetris.Common.Settings;

namespace Tetris.Client;

/// <summary>Общее состояние приложения: текущие настройки и место, где они хранятся.</summary>
public sealed class AppState
{
    public AppState(UserSettings settings, SettingsStore store)
    {
        Settings = settings;
        Store = store;
    }

    public UserSettings Settings { get; private set; }

    public SettingsStore Store { get; }

    /// <summary>Сохраняет новые настройки в файл и делает их текущими.</summary>
    public void Update(UserSettings settings)
    {
        Store.Save(settings);
        Settings = settings;
    }
}
