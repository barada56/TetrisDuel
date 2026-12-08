using System.Windows;
using Tetris.Common.Settings;

namespace Tetris.Client.Themes;

/// <summary>Переключение тем оформления: подменяет словарь ресурсов приложения (Themes\Dark.xaml или Light.xaml).</summary>
public static class ThemeManager
{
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
        merged.Clear();
        merged.Add(dictionary);
        return name;
    }
}
