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

/// <summary>Пользовательские настройки клиента. Хранятся в JSON-файле и редактируются вручную или из программы.</summary>
public sealed class UserSettings
{
    public const int CurrentVersion = 1;

    /// <summary>Версия формата файла — пригодится при будущих изменениях структуры.</summary>
    public int Version { get; set; } = CurrentVersion;

    public string Theme { get; set; } = ThemeNames.Dark;

    /// <summary>Действие → имя клавиши (например, "MoveLeft": "Left").</summary>
    public Dictionary<string, string> Controls { get; set; } = ControlActions.CreateDefaults();

    public static UserSettings CreateDefault() => new();
}
