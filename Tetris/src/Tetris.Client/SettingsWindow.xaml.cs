using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tetris.Client.Input;
using Tetris.Client.Localization;
using Tetris.Client.Themes;
using Tetris.Common.Settings;

namespace Tetris.Client;

/// <summary>
/// Окно настроек: тема, язык, адрес сервера, ник и назначение клавиш. Изменения проходят проверку
/// (SettingsValidator) перед сохранением; тема применяется сразу для предпросмотра и откатывается при отмене.
/// </summary>
public partial class SettingsWindow : Window
{
    // В списке хранится код темы/языка, а пользователю показывается локализованное название.
    private sealed record Choice(string Value, string Text)
    {
        public override string ToString() => Text;
    }

    private static readonly Choice[] Languages =
    {
        new(LanguageNames.Russian, "Русский"),
        new(LanguageNames.English, "English"),
    };

    private readonly AppState _app;
    private readonly string _originalTheme;
    private readonly string _originalLanguage;
    private readonly Dictionary<string, Button> _keyButtons = new();
    private UserSettings _working;
    private string? _capturing;
    private bool _loading;
    private bool _saved;

    public SettingsWindow(AppState app)
    {
        _app = app;
        _originalTheme = app.Settings.Theme;
        _originalLanguage = app.Settings.Language;
        _working = Clone(app.Settings);

        InitializeComponent();
        BuildKeyRows();
        LoadToUi();

        Closed += (_, _) =>
        {
            // Закрыли без сохранения — возвращаем прежнюю тему.
            if (!_saved) ThemeManager.Apply(_originalTheme);
        };
    }

    private static UserSettings Clone(UserSettings source) => new()
    {
        Version = source.Version,
        Theme = source.Theme,
        Language = source.Language,
        ServerUrl = source.ServerUrl,
        Nickname = source.Nickname,
        Controls = new Dictionary<string, string>(source.Controls, StringComparer.OrdinalIgnoreCase),
    };

    private void BuildKeyRows()
    {
        foreach (string action in ControlActions.All)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });

            var title = new TextBlock { Text = Loc.Get("Action." + action), VerticalAlignment = VerticalAlignment.Center };

            var button = new Button
            {
                Style = (Style)FindResource("UiButton"),
                Margin = new Thickness(0),
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 14,
                Tag = action,
            };
            button.Click += KeyButton_Click;
            Grid.SetColumn(button, 1);

            row.Children.Add(title);
            row.Children.Add(button);
            KeysPanel.Children.Add(row);
            _keyButtons[action] = button;
        }
    }

    private void LoadToUi()
    {
        _loading = true;
        var themes = ThemeNames.All.Select(t => new Choice(t, Loc.Get("Settings.Theme." + t))).ToList();
        ThemeBox.ItemsSource = themes;
        ThemeBox.SelectedItem = themes.FirstOrDefault(t => t.Value.Equals(_working.Theme, StringComparison.OrdinalIgnoreCase))
                                ?? themes.First(t => t.Value == ThemeNames.Dark);

        LanguageBox.ItemsSource = Languages;
        LanguageBox.SelectedItem = Languages.FirstOrDefault(l => l.Value.Equals(_working.Language, StringComparison.OrdinalIgnoreCase))
                                   ?? Languages[0];
        ServerBox.Text = _working.ServerUrl;
        NickBox.Text = _working.Nickname;
        ErrorText.Text = "";
        RefreshKeyButtons();
        _loading = false;
    }

    private void RefreshKeyButtons()
    {
        foreach (var pair in _keyButtons)
        {
            if (pair.Key == _capturing)
            {
                pair.Value.Content = Loc.Get("Settings.PressKey");
                continue;
            }

            string name = _working.Controls.TryGetValue(pair.Key, out string? value) ? value : "";
            pair.Value.Content = string.IsNullOrEmpty(name) ? "—"
                : KeyParser.TryParse(name, out Key key) ? KeyParser.Label(key) : name;
        }
    }

    // ---------- назначение клавиш ----------

    private void KeyButton_Click(object sender, RoutedEventArgs e)
    {
        _capturing = (string)((Button)sender).Tag;
        RefreshKeyButtons();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capturing == null) return;

        e.Handled = true;   // пока ждём клавишу, окно на неё не реагирует (иначе пробел «нажал» бы кнопку)

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if ((key == Key.Delete || key == Key.Back) && ControlActions.IsOptional(_capturing))
            _working.Controls[_capturing] = "";                        // убрать дополнительную клавишу
        else if (key != Key.Escape)
            _working.Controls[_capturing] = key.ToString();

        _capturing = null;
        RefreshKeyButtons();
    }

    // ---------- тема, сброс, сохранение ----------

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedItem is not Choice theme) return;

        _working.Theme = theme.Value;
        ThemeManager.Apply(theme.Value);   // предпросмотр сразу
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _capturing = null;
        _working = UserSettings.CreateDefault();
        LoadToUi();
        ThemeManager.Apply(_working.Theme);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _capturing = null;
        if (LanguageBox.SelectedItem is Choice language)
            _working.Language = language.Value;
        _working.ServerUrl = ServerBox.Text.Trim();
        _working.Nickname = NickBox.Text.Trim();

        var validation = SettingsValidator.Validate(_working, KeyParser.IsKnown);
        if (!validation.IsValid)
        {
            ErrorText.Text = string.Join("\n", validation.Errors);
            RefreshKeyButtons();
            return;
        }

        try
        {
            _app.Update(_working);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = Loc.Format("Settings.SaveFailed", ex.Message);
            return;
        }

        _saved = true;

        // Окна читают XAML-строки при создании, поэтому новый язык применяется после перезапуска.
        if (!string.Equals(_working.Language, _originalLanguage, StringComparison.OrdinalIgnoreCase))
            MessageBox.Show(this, Loc.Get("Settings.RestartNeeded"), Loc.Get("Settings.Title"),
                MessageBoxButton.OK, MessageBoxImage.Information);

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
