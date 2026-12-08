using System.Windows;

namespace Tetris.Client;

/// <summary>Главное меню: одиночная игра, сетевая игра, настройки.</summary>
public partial class MenuWindow : Window
{
    private readonly AppState _app;

    public MenuWindow(AppState app)
    {
        _app = app;
        InitializeComponent();
    }

    private void Solo_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        new MainWindow(_app.Settings).ShowDialog();
        Show();
    }

    private void Online_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        new LobbyWindow(_app).ShowDialog();
        Show();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
        => new SettingsWindow(_app) { Owner = this }.ShowDialog();

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}
