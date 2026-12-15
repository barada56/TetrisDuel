using System.Windows;
using Tetris.Client.Localization;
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

        var options = GameSettings.AllowedTimeLimits.Select(s => new TimeOption(s, LobbyItem.FormatTime(s))).ToList();
        TimeBox.ItemsSource = options;
        TimeBox.SelectedItem = options.First(o => o.Seconds == GameSettings.DefaultDuel.TimeLimitSeconds);
    }

    /// <summary>Выбранные параметры (действительны, если окно закрыто с результатом true).</summary>
    public GameSettings Settings { get; private set; } = GameSettings.DefaultDuel;

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        Settings = new GameSettings((int)LinesBox.SelectedItem, (int)LevelBox.SelectedItem,
            ((TimeOption)TimeBox.SelectedItem).Seconds);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

/// <summary>Вариант длительности матча в списке выбора.</summary>
public sealed record TimeOption(int Seconds, string Title);
