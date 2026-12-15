using Tetris.Common.Resources;
using System.Text.Json;

namespace Tetris.Common.Settings;

/// <summary>Чем закончилась загрузка настроек.</summary>
public enum SettingsLoadStatus
{
    /// <summary>Файл прочитан и прошёл проверку.</summary>
    Loaded,

    /// <summary>Файла не было — созданы настройки по умолчанию.</summary>
    CreatedDefault,

    /// <summary>Файл не удалось разобрать как JSON — используются значения по умолчанию.</summary>
    CorruptedUsingDefaults,

    /// <summary>Файл разобран, но не прошёл проверку — используются значения по умолчанию.</summary>
    InvalidUsingDefaults,
}

public sealed record SettingsLoadResult(UserSettings Settings, SettingsLoadStatus Status, IReadOnlyList<string> Errors);

/// <summary>
/// Чтение и запись пользовательских настроек в JSON-файл. Любая проблема с файлом
/// не приводит к падению программы: возвращаются настройки по умолчанию и список причин.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,   // в файле можно оставлять комментарии
        AllowTrailingCommas = true,
    };

    private readonly Func<string, bool> _isKnownKey;

    public SettingsStore(string filePath, Func<string, bool> isKnownKey)
    {
        FilePath = filePath;
        _isKnownKey = isKnownKey;
    }

    public string FilePath { get; }

    /// <summary>%AppData%\TetrisDuel\settings.json</summary>
    public static string DefaultFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TetrisDuel", "settings.json");

    public SettingsLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            var defaults = UserSettings.CreateDefault();
            var errors = new List<string>();
            try
            {
                Save(defaults);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add(Msg.Get("Store.CreateFailed", ex.Message));
            }
            return new SettingsLoadResult(defaults, SettingsLoadStatus.CreatedDefault, errors);
        }

        UserSettings? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(FilePath), JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new SettingsLoadResult(UserSettings.CreateDefault(), SettingsLoadStatus.CorruptedUsingDefaults,
                new[] { Msg.Get("Store.ReadFailed", ex.Message) });
        }

        if (parsed == null)
        {
            return new SettingsLoadResult(UserSettings.CreateDefault(), SettingsLoadStatus.CorruptedUsingDefaults,
                new[] { Msg.Get("Store.Empty") });
        }

        Normalize(parsed);

        var validation = SettingsValidator.Validate(parsed, _isKnownKey);
        if (!validation.IsValid)
            return new SettingsLoadResult(UserSettings.CreateDefault(), SettingsLoadStatus.InvalidUsingDefaults, validation.Errors);

        return new SettingsLoadResult(parsed, SettingsLoadStatus.Loaded, Array.Empty<string>());
    }

    /// <summary>Сохраняет настройки атомарно: сначала во временный файл, потом подмена.</summary>
    public void Save(UserSettings settings)
    {
        var validation = SettingsValidator.Validate(settings, _isKnownKey);
        if (!validation.IsValid)
            throw new InvalidOperationException("Нельзя сохранить некорректные настройки: " + validation);

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tempPath, FilePath, overwrite: true);
    }

    // Регистронезависимые имена действий и значения по умолчанию для отсутствующих (совместимость со старыми файлами).
    private static void Normalize(UserSettings settings)
    {
        var controls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in settings.Controls ?? new Dictionary<string, string>())
            controls[pair.Key] = pair.Value;

        foreach (var pair in ControlActions.CreateDefaults())
        {
            if (controls.ContainsKey(pair.Key)) continue;

            // Новая необязательная клавиша не должна отнимать клавишу, которую пользователь уже занял другим действием.
            bool taken = ControlActions.IsOptional(pair.Key)
                         && controls.Values.Any(v => string.Equals(v, pair.Value, StringComparison.OrdinalIgnoreCase));
            controls[pair.Key] = taken ? "" : pair.Value;
        }

        settings.Controls = controls;
    }
}
