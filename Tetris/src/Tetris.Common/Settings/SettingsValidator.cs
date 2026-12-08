using Tetris.Common.Validation;

namespace Tetris.Common.Settings;

/// <summary>Проверка пользовательских настроек.</summary>
public static class SettingsValidator
{
    private const string ReservedKey = "Escape";

    /// <param name="settings">Проверяемые настройки.</param>
    /// <param name="isKnownKey">
    /// Определяет, существует ли клавиша с таким именем. Передаётся снаружи, потому что тип
    /// System.Windows.Input.Key относится к WPF и недоступен в этой библиотеке.
    /// </param>
    public static ValidationResult Validate(UserSettings settings, Func<string, bool> isKnownKey)
    {
        var result = new ValidationResult();

        if (settings.Version != UserSettings.CurrentVersion)
            result.Add($"Неподдерживаемая версия настроек: {settings.Version} (ожидается {UserSettings.CurrentVersion}).");

        if (!ThemeNames.IsKnown(settings.Theme))
            result.Add($"Неизвестная тема «{settings.Theme}». Допустимо: {string.Join(", ", ThemeNames.All)}.");

        if (!Uri.TryCreate(settings.ServerUrl, UriKind.Absolute, out var serverUri)
            || (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
            result.Add("Адрес сервера должен быть полным адресом вида http://хост:порт или https://хост.");

        if (!string.IsNullOrEmpty(settings.Nickname))
        {
            foreach (string error in NicknameValidator.Validate(settings.Nickname).Errors)
                result.Add(error);
        }

        // Приводим к регистронезависимому словарю, чтобы "left" и "Left" считались одним именем.
        var controls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in settings.Controls ?? new Dictionary<string, string>())
            controls[pair.Key] = pair.Value;

        foreach (var name in controls.Keys)
            if (!ControlActions.All.Contains(name, StringComparer.OrdinalIgnoreCase))
                result.Add($"Неизвестное действие управления «{name}».");

        var assigned = new List<(string Action, string Key)>();
        foreach (var action in ControlActions.All)
        {
            if (!controls.TryGetValue(action, out var key) || string.IsNullOrWhiteSpace(key))
            {
                result.Add($"Для действия «{action}» не назначена клавиша.");
                continue;
            }

            if (!isKnownKey(key))
            {
                result.Add($"Клавиша «{key}» (действие «{action}») не существует.");
                continue;
            }

            if (key.Equals(ReservedKey, StringComparison.OrdinalIgnoreCase))
            {
                result.Add($"Клавиша {ReservedKey} зарезервирована для паузы и не может быть назначена на «{action}».");
                continue;
            }

            assigned.Add((action, key));
        }

        foreach (var group in assigned.GroupBy(a => a.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            result.Add($"Клавиша «{group.Key}» назначена сразу на несколько действий: {string.Join(", ", group.Select(g => g.Action))}.");

        return result;
    }
}
