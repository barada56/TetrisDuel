using System.Windows;
using Tetris.Common.Settings;

namespace Tetris.Client.Themes;

/// <summary>Переключение тем оформления: подменяет словарь цветов (Themes\Dark.xaml или Light.xaml).</summary>
public static class ThemeManager
{
    private static ResourceDictionary? _current;

    /// <returns>Название применённой темы (неизвестное название заменяется на тёмную).</returns>
    public static string Apply(string requestedTheme)
    {
        string name = ThemeNames.All.FirstOrDefault(t => t.Equals(requestedTheme, StringComparison.OrdinalIgnoreCase))
                      ?? ThemeNames.Dark;

        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{name}.xaml", UriKind.Absolute)
        };

        var merged = Application.Current.Resources.MergedDictionaries;
        if (_current != null) merged.Remove(_current);
        merged.Add(dictionary);
        _current = dictionary;
        return name;
    }
}
