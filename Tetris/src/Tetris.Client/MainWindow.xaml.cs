using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Serilog;
using Tetris.Client.Input;
using Tetris.Common.Settings;
using Tetris.Core;

namespace Tetris.Client;

public partial class MainWindow : Window
{
    private const double CellSize = 30.0;
    private const double TickDuration = 1.0 / 60.0;

    // «Модули» логирования: у каждого свой уровень в appsettings.json (раздел Override).
    private static ILogger GameLog => Log.ForContext("SourceContext", "Tetris.Client.Game");
    private static ILogger UiLog => Log.ForContext("SourceContext", "Tetris.Client.Ui");

    private readonly UserSettings _settings;

    // Клавиша -> действие игрока. Строится из настроек (settings.json), а не зашита в код.
    private readonly Dictionary<Key, PlayerAction> _bindings = new();
    private Key _pauseKey;

    // Автоповтор удерживаемых клавиш (DAS/ARR) считается в тиках игры.
    private readonly InputRepeater _repeater = new();

    // Кисти берутся из ресурсов текущей темы один раз, а не на каждую клетку каждого кадра.
    private readonly Dictionary<PieceKind, SolidColorBrush> _pieceBrushes = new();
    private SolidColorBrush _gridCellBrush = new(Colors.Gray);
    private SolidColorBrush _cellStrokeBrush = new(Colors.White);

    private GameState _game;
    private int _loggedPiecesLocked;

    private readonly Stopwatch _clock = new();
    private TimeSpan _lastFrame;
    private double _accumulator;

    private bool _isPaused;
    private bool _isGameOver;

    private readonly List<PlayerAction> _pendingActions = new();

    private readonly HashSet<Key> _pressedKeys = new();

    public MainWindow(UserSettings settings)
    {
        _settings = settings;

        InitializeComponent();

        BuildBindings();
        BuildControlsHint();
        LoadThemeColors();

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
            UiLog.Information("Главное окно закрыто");
        };
        Deactivated += (_, _) =>
        {
            // Окно потеряло фокус: отпускания клавиш мы не увидим, поэтому сбрасываем всё удерживаемое.
            _pressedKeys.Clear();
            _repeater.Reset();
        };
    }

    // ============================================================
    // НАСТРОЙКИ: УПРАВЛЕНИЕ И ТЕМА
    // ============================================================

    private void BuildBindings()
    {
        _bindings.Clear();

        Bind(ControlActions.MoveLeft, PlayerAction.MoveLeft);
        Bind(ControlActions.MoveRight, PlayerAction.MoveRight);
        Bind(ControlActions.SoftDrop, PlayerAction.SoftDrop);
        Bind(ControlActions.HardDrop, PlayerAction.HardDrop);
        Bind(ControlActions.RotateCW, PlayerAction.RotateCW);
        Bind(ControlActions.RotateCCW, PlayerAction.RotateCCW);
        Bind(ControlActions.Hold, PlayerAction.Hold);

        _pauseKey = KeyOf(ControlActions.Pause);
    }

    // Настройки уже прошли проверку (SettingsValidator), поэтому разбор клавиш не может завершиться ошибкой.
    private void Bind(string action, PlayerAction playerAction)
        => _bindings[KeyOf(action)] = playerAction;

    private Key KeyOf(string action) => KeyParser.Parse(_settings.Controls[action]);

    private void BuildControlsHint()
    {
        ControlsPanel.Children.Clear();

        AddHint($"{Label(ControlActions.MoveLeft)} {Label(ControlActions.MoveRight)}  Движение");
        AddHint($"{Label(ControlActions.RotateCW)}  Поворот");
        AddHint($"{Label(ControlActions.RotateCCW)}  Поворот назад");
        AddHint($"{Label(ControlActions.SoftDrop)}  Мягкий сброс");
        AddHint($"{Label(ControlActions.HardDrop)}  Жёсткий сброс");
        AddHint($"{Label(ControlActions.Hold)}  Hold");
        AddHint($"{Label(ControlActions.Pause)}  Пауза");
    }

    private string Label(string action) => KeyParser.Label(KeyOf(action));

    private void AddHint(string text)
    {
        ControlsPanel.Children.Add(new TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 4, 0, 4),
            TextWrapping = TextWrapping.Wrap
        });
    }

    private void LoadThemeColors()
    {
        foreach (PieceKind kind in Enum.GetValues(typeof(PieceKind)))
            _pieceBrushes[kind] = CreateFrozenBrush((Color)FindResource($"Piece{kind}Color"));

        _gridCellBrush = CreateFrozenBrush((Color)FindResource("GridCellColor"));
        _cellStrokeBrush = CreateFrozenBrush((Color)FindResource("CellStrokeColor"));
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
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
            // Автоповтор удерживаемых клавиш добавляет вводы к тем, что нажаты в этом тике.
            _repeater.Update(_pendingActions);

            PlayerAction[] actions = _pendingActions.ToArray();
            _pendingActions.Clear();

            _game.Tick(actions);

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

        OverlayTitle.Text = "GAME OVER";
        OverlayHint.Text = $"Счёт: {_game.Score:N0}\nЛинии: {_game.Lines}\n\nENTER — новая игра";
        PauseOverlay.Visibility = Visibility.Visible;

        PauseButton.Content = "Игра окончена";
        PauseButton.IsEnabled = false;
    }

    // ============================================================
    // ОТРИСОВКА
    // ============================================================

    private void RenderGame()
    {
        GameCanvas.Children.Clear();

        DrawGrid();
        DrawLockedPieces();
        DrawGhost();
        DrawCurrentPiece();

        RenderPreview(NextCanvas, _game.NextPiece);
        RenderPreview(HoldCanvas, _game.HeldPiece);

        ScoreText.Text = _game.Score.ToString("N0");
        LinesText.Text = _game.Lines.ToString();
        LevelText.Text = _game.Level.ToString();
    }

    private void DrawGrid()
    {
        for (int y = 0; y < GameState.Height - GameState.HiddenRows; y++)
        {
            for (int x = 0; x < GameState.Width; x++)
            {
                var rectangle = new Rectangle
                {
                    Width = CellSize - 1,
                    Height = CellSize - 1,
                    Fill = _gridCellBrush
                };

                Canvas.SetLeft(rectangle, x * CellSize);
                Canvas.SetTop(rectangle, y * CellSize);

                GameCanvas.Children.Add(rectangle);
            }
        }
    }

    private void DrawLockedPieces()
    {
        for (int y = 0; y < 20; y++)
        {
            for (int x = 0; x < GameState.Width; x++)
            {
                int value = _game.GetCell(x, y);

                if (value == 0)
                    continue;

                DrawCell(
                    GameCanvas,
                    x,
                    y,
                    (PieceKind)value);
            }
        }
    }

    private void DrawCurrentPiece()
    {
        var piece = _game.CurrentView;

        DrawPiece(
            GameCanvas,
            piece.Kind,
            piece.Rotation,
            piece.X,
            piece.Y - GameState.HiddenRows);
    }

    private void DrawGhost()
    {
        var piece = _game.CurrentView;

        // Если фигура уже стоит на «призраке», отдельно его не рисуем.
        if (_game.CurrentGhostY == piece.Y)
            return;

        int ghostY = _game.CurrentGhostY - GameState.HiddenRows;

        DrawPiece(
            GameCanvas,
            piece.Kind,
            piece.Rotation,
            piece.X,
            ghostY,
            true);
    }

    private void DrawPiece(
        Canvas canvas,
        PieceKind kind,
        int rotation,
        int x,
        int y,
        bool ghost = false)
    {
        bool[,] matrix = PieceDefinitions.Matrix(kind, rotation);

        int size = matrix.GetLength(0);

        for (int dy = 0; dy < size; dy++)
        {
            for (int dx = 0; dx < size; dx++)
            {
                if (!matrix[dx, dy])
                    continue;

                int drawX = x + dx;
                int drawY = y + dy;

                if (drawY < 0 || drawY >= 20)
                    continue;

                if (drawX < 0 || drawX >= GameState.Width)
                    continue;

                if (ghost)
                {
                    DrawGhostCell(canvas, drawX, drawY, kind);
                }
                else
                {
                    DrawCell(canvas, drawX, drawY, kind);
                }
            }
        }
    }

    private void DrawCell(
        Canvas canvas,
        int x,
        int y,
        PieceKind kind)
    {
        var rectangle = new Rectangle
        {
            Width = CellSize - 2,
            Height = CellSize - 2,
            RadiusX = 3,
            RadiusY = 3,
            Fill = _pieceBrushes[kind],
            Stroke = _cellStrokeBrush,
            StrokeThickness = 0.5
        };

        Canvas.SetLeft(rectangle, x * CellSize + 1);
        Canvas.SetTop(rectangle, y * CellSize + 1);

        canvas.Children.Add(rectangle);
    }

    private void DrawGhostCell(
        Canvas canvas,
        int x,
        int y,
        PieceKind kind)
    {
        var rectangle = new Rectangle
        {
            Width = CellSize - 2,
            Height = CellSize - 2,
            RadiusX = 3,
            RadiusY = 3,
            Fill = Brushes.Transparent,
            Stroke = _pieceBrushes[kind],
            StrokeThickness = 1.5,
            Opacity = 0.7
        };

        Canvas.SetLeft(rectangle, x * CellSize + 1);
        Canvas.SetTop(rectangle, y * CellSize + 1);

        canvas.Children.Add(rectangle);
    }

    // ============================================================
    // ПРЕДПРОСМОТР ФИГУР
    // ============================================================

    private void RenderPreview(Canvas canvas, PieceKind? kind)
    {
        canvas.Children.Clear();

        if (kind is null)
            return;

        bool[,] matrix = PieceDefinitions.Matrix(kind.Value, 0);

        int size = matrix.GetLength(0);

        // Центрируем по реальным границам фигуры, а не по всей матрице:
        // в стандартном положении SRS фигуры прижаты к верху матрицы.
        int minX = size, maxX = -1, minY = size, maxY = -1;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (!matrix[x, y])
                    continue;

                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        double previewCell = 22;

        double pieceWidth = (maxX - minX + 1) * previewCell;
        double pieceHeight = (maxY - minY + 1) * previewCell;

        double offsetX = (canvas.Width - pieceWidth) / 2;
        double offsetY = (canvas.Height - pieceHeight) / 2;

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                if (!matrix[x, y])
                    continue;

                var rectangle = new Rectangle
                {
                    Width = previewCell - 2,
                    Height = previewCell - 2,
                    RadiusX = 3,
                    RadiusY = 3,
                    Fill = _pieceBrushes[kind.Value]
                };

                Canvas.SetLeft(
                    rectangle,
                    offsetX + (x - minX) * previewCell);

                Canvas.SetTop(
                    rectangle,
                    offsetY + (y - minY) * previewCell);

                canvas.Children.Add(rectangle);
            }
        }
    }

    // ============================================================
    // УПРАВЛЕНИЕ КЛАВИАТУРОЙ
    // ============================================================

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Повторные события «клавиша зажата» от Windows игнорируем:
        // автоповтор для движения и мягкого сброса делает InputRepeater по тикам игры.
        if (!_pressedKeys.Add(e.Key))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == _pauseKey || e.Key == Key.Escape)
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

        if (_bindings.TryGetValue(e.Key, out PlayerAction action))
        {
            // Заодно не даём, например, пробелу «нажать» кнопку, у которой фокус.
            e.Handled = true;
            _pendingActions.Add(action);
            _repeater.Press(action);
        }
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        _pressedKeys.Remove(e.Key);

        if (_bindings.TryGetValue(e.Key, out PlayerAction action))
            _repeater.Release(action);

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

        OverlayTitle.Text = "ПАУЗА";
        OverlayHint.Text = $"Нажмите {KeyParser.Label(_pauseKey)} для продолжения";

        PauseOverlay.Visibility = _isPaused
            ? Visibility.Visible
            : Visibility.Collapsed;

        PauseButton.Content = _isPaused
            ? "Продолжить"
            : "Пауза";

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

        _pendingActions.Clear();
        _pressedKeys.Clear();
        _repeater.Reset();

        _accumulator = 0;
        _lastFrame = _clock.Elapsed;

        PauseOverlay.Visibility = Visibility.Collapsed;
        PauseButton.Content = "Пауза";
        PauseButton.IsEnabled = true;

        RenderGame();

        Keyboard.Focus(this);
    }
}
