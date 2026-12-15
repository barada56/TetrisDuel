using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Serilog;
using Tetris.Client.Input;
using Tetris.Client.Localization;
using Tetris.Client.Rendering;
using Tetris.Common.Settings;
using Tetris.Core;

namespace Tetris.Client;

/// <summary>Одиночная игра. Логика целиком в Tetris.Core, здесь: игровой цикл, ввод, подсказки и пауза.</summary>
public partial class MainWindow : Window
{
    private const double TickDuration = 1.0 / 60.0;
    private const double CellSize = 30.0;
    private const double PreviewCell = 22.0;

    // «Модули» логирования: у каждого свой уровень в appsettings.json (раздел Override).
    private static ILogger GameLog => Log.ForContext("SourceContext", "Tetris.Client.Game");
    private static ILogger UiLog => Log.ForContext("SourceContext", "Tetris.Client.Ui");

    private readonly GameInput _input;
    private readonly ThemeBrushes _brushes;

    private GameState _game;
    private int _loggedPiecesLocked;

    private readonly Stopwatch _clock = new();
    private TimeSpan _lastFrame;
    private double _accumulator;

    private bool _isPaused;
    private bool _isGameOver;

    public MainWindow(UserSettings settings)
    {
        InitializeComponent();

        _input = new GameInput(settings);
        _brushes = ThemeBrushes.Load(this);

        BuildControlsHint();

        _game = CreateGame();
        RenderGame();

        _clock.Start();
        _lastFrame = _clock.Elapsed;

        CompositionTarget.Rendering += OnRendering;

        Loaded += (_, _) =>
        {
            Focusable = true;
            Focus();
            Keyboard.Focus(this);
        };
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnRendering;
            _clock.Stop();
            UiLog.Information("Окно одиночной игры закрыто");
        };
        Deactivated += (_, _) =>
        {
            // Окно потеряло фокус: отпускания клавиш мы не увидим, поэтому сбрасываем всё удерживаемое.
            _input.Reset();
        };
    }

    // ============================================================
    // ПОДСКАЗКИ УПРАВЛЕНИЯ
    // ============================================================

    private void BuildControlsHint()
    {
        ControlsPanel.Children.Clear();

        AddHint($"{_input.Label(ControlActions.MoveLeft)} {_input.Label(ControlActions.MoveRight)}  {Loc.Get("Game.Hint.Move")}");
        string rotate = _input.Label(ControlActions.RotateCW);
        if (_input.IsBound(ControlActions.RotateCWAlt))
            rotate += " / " + _input.Label(ControlActions.RotateCWAlt);
        AddHint($"{rotate}  {Loc.Get("Game.Hint.Rotate")}");
        AddHint($"{_input.Label(ControlActions.RotateCCW)}  {Loc.Get("Game.Hint.RotateBack")}");
        AddHint($"{_input.Label(ControlActions.SoftDrop)}  {Loc.Get("Action.SoftDrop")}");
        AddHint($"{_input.Label(ControlActions.HardDrop)}  {Loc.Get("Action.HardDrop")}");
        AddHint($"{_input.Label(ControlActions.Hold)}  {Loc.Get("Game.Hint.Hold")}");
        AddHint($"{_input.Label(ControlActions.Pause)}  {Loc.Get("Action.Pause")}");
    }

    private void AddHint(string text)
    {
        ControlsPanel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 4, 0, 4),
            TextWrapping = TextWrapping.Wrap
        });
    }

    // ============================================================
    // ИГРОВОЙ ЦИКЛ
    // ============================================================

    private GameState CreateGame()
    {
        ulong seed = (ulong)DateTime.UtcNow.Ticks;
        GameLog.Information("Новая игра, seed {Seed}", seed);
        _loggedPiecesLocked = 0;
        return new GameState(seed);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_isPaused || _isGameOver)
        {
            _lastFrame = _clock.Elapsed;
            return;
        }

        TimeSpan currentTime = _clock.Elapsed;

        double deltaTime = (currentTime - _lastFrame).TotalSeconds;

        _lastFrame = currentTime;

        // Защита от слишком большого скачка времени.
        deltaTime = Math.Min(deltaTime, 0.25);

        _accumulator += deltaTime;

        while (_accumulator >= TickDuration)
        {
            // Нажатия плюс автоповтор удерживаемых клавиш.
            _game.Tick(_input.NextTick());

            _accumulator -= TickDuration;

            LogProgress();

            if (_game.IsGameOver)
            {
                OnGameOver();
                break;
            }
        }

        RenderGame();
    }

    private void LogProgress()
    {
        if (_game.PiecesLocked == _loggedPiecesLocked)
            return;

        _loggedPiecesLocked = _game.PiecesLocked;
        GameLog.Debug("Фигура зафиксирована: №{Piece}, линии {Lines}, счёт {Score}, уровень {Level}",
            _game.PiecesLocked, _game.Lines, _game.Score, _game.Level);
    }

    private void OnGameOver()
    {
        _isGameOver = true;

        GameLog.Information(
            "Игра окончена: счёт {Score}, линии {Lines}, уровень {Level}, фигур {Pieces}, тиков {Ticks}",
            _game.Score, _game.Lines, _game.Level, _game.PiecesLocked, _game.TickCount);

        OverlayTitle.Text = Loc.Get("Game.OverTitle");
        OverlayHint.Text = Loc.Format("Game.OverHint", _game.Score, _game.Lines);
        PauseOverlay.Visibility = Visibility.Visible;

        PauseButton.Content = Loc.Get("Game.OverButton");
        PauseButton.IsEnabled = false;
    }

    // ============================================================
    // ОТРИСОВКА
    // ============================================================

    private void RenderGame()
    {
        BoardRenderer.DrawBoard(GameCanvas, _game, CellSize, _brushes, showGhost: true);
        BoardRenderer.DrawPreview(NextCanvas, _game.NextPiece, PreviewCell, _brushes);
        BoardRenderer.DrawPreview(HoldCanvas, _game.HeldPiece, PreviewCell, _brushes);

        ScoreText.Text = _game.Score.ToString("N0");
        LinesText.Text = _game.Lines.ToString();
        LevelText.Text = _game.Level.ToString();
    }

    // ============================================================
    // УПРАВЛЕНИЕ КЛАВИАТУРОЙ
    // ============================================================

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Повторные события «клавиша зажата» от Windows игнорируем:
        // автоповтор для движения и мягкого сброса делает InputRepeater по тикам игры.
        if (!_input.Press(e.Key))
        {
            e.Handled = true;
            return;
        }

        if (_input.IsPauseKey(e.Key))
        {
            e.Handled = true;
            TogglePause();
            return;
        }

        if (_isGameOver && e.Key == Key.Enter)
        {
            e.Handled = true;
            StartNewGame();
            return;
        }

        if (_isPaused || _isGameOver)
        {
            e.Handled = true;
            return;
        }

        // Заодно не даём, например, пробелу «нажать» кнопку, у которой фокус.
        if (_input.TryQueue(e.Key))
            e.Handled = true;
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        _input.Release(e.Key);
        e.Handled = true;
    }

    // ============================================================
    // ПАУЗА И ПЕРЕЗАПУСК
    // ============================================================

    private void TogglePause()
    {
        if (_isGameOver)
            return;

        _isPaused = !_isPaused;

        OverlayTitle.Text = Loc.Get("Game.Paused");
        OverlayHint.Text = Loc.Format("Game.PauseHint", KeyParser.Label(_input.PauseKey));

        PauseOverlay.Visibility = _isPaused
            ? Visibility.Visible
            : Visibility.Collapsed;

        PauseButton.Content = _isPaused
            ? Loc.Get("Game.Resume")
            : Loc.Get("Action.Pause");

        _lastFrame = _clock.Elapsed;

        GameLog.Information(_isPaused ? "Пауза включена" : "Пауза снята");
    }

    private void PauseButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        TogglePause();
        Keyboard.Focus(this);
    }

    private void RestartButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        StartNewGame();
    }

    private void StartNewGame()
    {
        if (!_isGameOver)
        {
            GameLog.Information("Партия прервана игроком: счёт {Score}, линии {Lines}", _game.Score, _game.Lines);
        }

        _game = CreateGame();

        _isPaused = false;
        _isGameOver = false;

        _input.Reset();

        _accumulator = 0;
        _lastFrame = _clock.Elapsed;

        PauseOverlay.Visibility = Visibility.Collapsed;
        PauseButton.Content = Loc.Get("Action.Pause");
        PauseButton.IsEnabled = true;

        RenderGame();

        Keyboard.Focus(this);
    }
}
