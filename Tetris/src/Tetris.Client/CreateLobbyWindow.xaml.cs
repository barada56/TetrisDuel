using System.Windows;
using Tetris.Core;

namespace Tetris.Client;

/// <summary>Окно создания лобби: хост выбирает параметры игры (они одинаковы для обоих игроков).</summary>
public partial class CreateLobbyWindow : Window
{
    public CreateLobbyWindow()
    {
        InitializeComponent();

        LinesBox.ItemsSource = GameSettings.AllowedLinesPerLevel;
        LinesBox.SelectedItem = GameSettings.Default.LinesPerLevel;

        LevelBox.ItemsSource = Enumerable.Range(GameSettings.MinStartLevel, GameSettings.MaxStartLevel).ToList();
        LevelBox.SelectedItem = GameSettings.Default.StartLevel;
    }

    /// <summary>Выбранные параметры (действительны, если окно закрыто с результатом true).</summary>
    public GameSettings Settings { get; private set; } = GameSettings.Default;

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        Settings = new GameSettings((int)LinesBox.SelectedItem, (int)LevelBox.SelectedItem);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
