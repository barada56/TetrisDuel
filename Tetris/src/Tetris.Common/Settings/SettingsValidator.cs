using Tetris.Common.Resources;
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
            result.Add(Msg.Get("Settings.Version", settings.Version, UserSettings.CurrentVersion));

        if (!ThemeNames.IsKnown(settings.Theme))
            result.Add(Msg.Get("Settings.Theme", settings.Theme, string.Join(", ", ThemeNames.All)));

        if (!LanguageNames.IsKnown(settings.Language))
            result.Add(Msg.Get("Settings.Language", settings.Language, string.Join(", ", LanguageNames.All)));

        if (!Uri.TryCreate(settings.ServerUrl, UriKind.Absolute, out var serverUri)
            || (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
            result.Add(Msg.Get("Settings.ServerUrl"));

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
                result.Add(Msg.Get("Settings.UnknownAction", name));

        var assigned = new List<(string Action, string Key)>();
        foreach (var action in ControlActions.All)
        {
            if (!controls.TryGetValue(action, out var key) || string.IsNullOrWhiteSpace(key))
            {
                if (!ControlActions.IsOptional(action))
                    result.Add(Msg.Get("Settings.NoKey", action));
                continue;
            }

            if (!isKnownKey(key))
            {
                result.Add(Msg.Get("Settings.KeyUnknown", key, action));
                continue;
            }

            if (key.Equals(ReservedKey, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(Msg.Get("Settings.KeyReserved", ReservedKey, action));
                continue;
            }

            assigned.Add((action, key));
        }

        foreach (var group in assigned.GroupBy(a => a.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            result.Add(Msg.Get("Settings.KeyDuplicate", group.Key, string.Join(", ", group.Select(g => g.Action))));

        return result;
    }
}
