using System.Globalization;

namespace Tetris.Common.Settings;

/// <summary>Названия тем оформления.</summary>
public static class ThemeNames
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    public static readonly IReadOnlyList<string> All = new[] { Dark, Light };

    public static bool IsKnown(string? name)
        => name != null && All.Contains(name, StringComparer.OrdinalIgnoreCase);
}



/// <summary>Поддерживаемые языки интерфейса.</summary>
public static class LanguageNames
{
    public const string Russian = "ru";
    public const string English = "en";

    public static readonly IReadOnlyList<string> All = new[] { Russian, English };

    public static bool IsKnown(string? name)
        => name != null && All.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Для русской системы выбирается русский, для остальных — английский.</summary>
    public static string Detect(CultureInfo? uiCulture = null)
        => (uiCulture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName
            .Equals(Russian, StringComparison.OrdinalIgnoreCase) ? Russian : English;
}

/// <summary>Пользовательские настройки клиента. Хранятся в JSON-файле и редактируются вручную или из программы.</summary>
public sealed class UserSettings
{
    public const int CurrentVersion = 1;

    /// <summary>Версия формата файла — пригодится при будущих изменениях структуры.</summary>
    public int Version { get; set; } = CurrentVersion;

    public string Theme { get; set; } = ThemeNames.Dark;

    /// <summary>Язык интерфейса ("ru" или "en"). В старых settings.json применяется язык системы.</summary>
    public string Language { get; set; } = LanguageNames.Detect();

    /// <summary>Адрес сервера для сетевой игры.</summary>
    public string ServerUrl { get; set; } = "http://localhost:5000";

    /// <summary>Ник по умолчанию (можно оставить пустым и вводить при подключении).</summary>
    public string Nickname { get; set; } = "";

    /// <summary>Действие → имя клавиши (например, "MoveLeft": "Left").</summary>
    public Dictionary<string, string> Controls { get; set; } = ControlActions.CreateDefaults();

    public static UserSettings CreateDefault() => new();
}
