using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Serilog;
using Tetris.Client.Input;
using Tetris.Client.Localization;
using Tetris.Client.Net;
using Tetris.Client.Rendering;
using Tetris.Common.Settings;
using Tetris.Contracts;
using Tetris.Core;
using Tetris.Duel;

namespace Tetris.Client;

/// <summary>
/// Окно дуэли. Своя доска играется локально (управление без задержки), вводы уходят на сервер пакетами;
/// доска соперника проигрывается по его вводам, которые присылает сервер. Победитель определяется сервером.
/// </summary>
public partial class DuelWindow : Window
{
    private const double TickDuration = 1.0 / 60.0;
    private const double OwnCell = 30;
    private const double OpponentCell = 15;

    private static ILogger NetLog => Log.ForContext("SourceContext", "Tetris.Client.Net");

    private readonly IGameConnection _connection;
    private readonly MatchStartedDto _match;
    private readonly string _myNick;
    private readonly DuelSession _session;
    private readonly GameInput _input;
    private readonly ThemeBrushes _brushes;

    // События от сервера приходят в фоновых потоках; игровой цикл разбирает очередь в потоке интерфейса.
    private readonly ConcurrentQueue<OpponentInputsDto> _incoming = new();

    private readonly Stopwatch _clock = new();
    private readonly TimeSpan _startAt;
    private TimeSpan _lastFrame;
    private double _accumulator;
    private bool _started;
    private bool _ownGameOverShown;
    private bool _connectionLost;
    private MatchEndedDto? _result;
    private int _lastCountdown = -1;

    public DuelWindow(AppState app, IGameConnection connection, MatchStartedDto match, string myNick)
    {
        _connection = connection;
        _match = match;
        _myNick = myNick;

        InitializeComponent();

        _brushes = ThemeBrushes.Load(this);
        _input = new GameInput(app.Settings);
        _session = new DuelSession(match.MatchId, match.Seed, match.Settings, match.Opponent);

        MyNameText.Text = myNick;
        OpponentNameText.Text = match.Opponent;
        StatusText.Text = Loc.Format("Duel.Controls",
            _input.Label(ControlActions.MoveLeft), _input.Label(ControlActions.MoveRight),
            _input.Label(ControlActions.RotateCW), _input.Label(ControlActions.HardDrop));

        connection.OpponentInputs += OnOpponentInputs;
        connection.MatchEnded += OnMatchEnded;
        connection.ConnectionLost += OnConnectionLost;

        _clock.Start();
        _startAt = TimeSpan.FromMilliseconds(match.CountdownMs);
        _lastFrame = _clock.Elapsed;

        ShowOverlay(Loc.Get("Duel.GetReady"), Loc.Format("Duel.VsOpponent", match.Opponent), showClose: false);

        CompositionTarget.Rendering += OnRendering;
        Deactivated += (_, _) => _input.Reset();
        Closing += (_, _) => LeaveIfStillPlaying();
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnRendering;
            _connection.OpponentInputs -= OnOpponentInputs;
            _connection.MatchEnded -= OnMatchEnded;
            _connection.ConnectionLost -= OnConnectionLost;
            _clock.Stop();
        };
    }

    // ================================================================== события от сервера (фоновые потоки)

    private void OnOpponentInputs(OpponentInputsDto dto) => _incoming.Enqueue(dto);

    private void OnMatchEnded(MatchEndedDto dto)
    {
        if (dto.MatchId != _match.MatchId) return;
        Dispatcher.BeginInvoke(new Action(() => ShowResult(dto)));
    }

    private void OnConnectionLost(string reason)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_result != null) return;
            _connectionLost = true;
            NetLog.Warning("Связь потеряна во время матча {MatchId}: {Reason}", _match.MatchId, reason);
            ShowOverlay(Loc.Get("Duel.ConnectionLostTitle"), Loc.Get("Duel.ConnectionLostHint"), showClose: true);
            SurrenderButton.IsEnabled = false;
        }));

    // ================================================================== игровой цикл

    private void OnRendering(object? sender, EventArgs e)
    {
        TimeSpan now = _clock.Elapsed;
        double deltaTime = Math.Min((now - _lastFrame).TotalSeconds, 0.25);
        _lastFrame = now;

        // Вводы соперника применяем в потоке интерфейса, чтобы не было гонок с отрисовкой.
        while (_incoming.TryDequeue(out OpponentInputsDto? dto))
            _session.ApplyOpponent(dto);

        if (_result == null && !_connectionLost)
        {
            if (now < _startAt)
            {
                ShowCountdown(now);
            }
            else
            {
                if (!_started) StartPlaying();
                RunTicks(deltaTime);
            }
        }

        Render();
    }

    private void ShowCountdown(TimeSpan now)
    {
        int seconds = (int)Math.Ceiling((_startAt - now).TotalSeconds);
        if (seconds == _lastCountdown) return;

        _lastCountdown = seconds;
        ShowOverlay(seconds.ToString(), Loc.Format("Duel.VsOpponent", _match.Opponent), showClose: false);
    }

    private void StartPlaying()
    {
        _started = true;
        _accumulator = 0;
        Overlay.Visibility = Visibility.Collapsed;
        NetLog.Information("Матч {MatchId}: игра началась", _match.MatchId);
    }

    private void RunTicks(double deltaTime)
    {
        _accumulator += deltaTime;

        while (_accumulator >= TickDuration && !_session.Own.IsFinished)
        {
            _accumulator -= TickDuration;
            _session.Tick(_input.NextTick());

            if (_session.IsBatchDue)
                Send(_session.TakeBatch());
        }

        // Партия закончилась (поле заполнено или вышло время): отправляем последний пакет, чтобы сервер увидел конец.
        if (_session.Own.IsFinished)
        {
            if (_session.IsBatchDue)
                Send(_session.TakeBatch());

            if (!_ownGameOverShown)
            {
                _ownGameOverShown = true;
                StatusText.Text = _session.Own.IsGameOver
                    ? Loc.Format("Duel.OwnGameOver", _session.Own.Score)
                    : Loc.Format("Duel.OwnTimeUp", _session.Own.Score);
                NetLog.Information("Матч {MatchId}: моя игра закончилась, счёт {Score}", _match.MatchId, _session.Own.Score);
            }
        }
    }

    private void Send(OutgoingBatch? batch)
    {
        if (batch != null)
            _ = SendAsync(batch);   // порядок сообщений сохраняется: SignalR отправляет их в порядке вызова
    }

    private async Task SendAsync(OutgoingBatch batch)
    {
        try
        {
            CommandResult result = await _connection.SendInputsAsync(_match.MatchId, batch.UpToTick, batch.Inputs);
            if (!result.Ok)
                NetLog.Debug("Сервер отклонил пакет вводов: {Error}", result.Error);
        }
        catch (Exception ex)
        {
            NetLog.Warning(ex, "Не удалось отправить вводы");
        }
    }

    // ================================================================== отрисовка

    private void Render()
    {
        BoardRenderer.DrawBoard(OwnCanvas, _session.Own, OwnCell, _brushes, showGhost: true);
        BoardRenderer.DrawPreview(HoldCanvas, _session.Own.HeldPiece, 22, _brushes);
        BoardRenderer.DrawPreview(NextCanvas, _session.Own.NextPiece, 22, _brushes);

        BoardRenderer.DrawBoard(OpponentCanvas, _session.Opponent.State, OpponentCell, _brushes, showGhost: false);

        ScoreText.Text = _session.Own.Score.ToString("N0");
        LinesText.Text = _session.Own.Lines.ToString();
        LevelText.Text = _session.Own.Level.ToString();

        // Оставшееся время партии (округляем вверх, чтобы «0:00» было только когда время действительно вышло).
        int ticksLeft = Math.Max(0, _session.Own.TimeLimitTicks - _session.Own.TickCount);
        int secondsLeft = (ticksLeft + GameState.TicksPerSecond - 1) / GameState.TicksPerSecond;
        TimeText.Text = $"{secondsLeft / 60}:{secondsLeft % 60:00}";

        OpponentStatsText.Text = Loc.Format("Duel.OpponentStats", _session.Opponent.State.Score, _session.Opponent.State.Lines);
    }

    private void ShowOverlay(string title, string hint, bool showClose)
    {
        OverlayTitle.Text = title;
        OverlayHint.Text = hint;
        CloseButton.Visibility = showClose ? Visibility.Visible : Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
    }

    private void ShowResult(MatchEndedDto dto)
    {
        _result = dto;

        bool draw = dto.Winner == null;
        bool won = string.Equals(dto.Winner, _myNick, StringComparison.OrdinalIgnoreCase);
        string title = draw ? Loc.Get("Duel.Draw") : won ? Loc.Get("Duel.Win") : Loc.Get("Duel.Lose");

        NetLog.Information("Матч {MatchId} закончен: {Title}, причина {Reason}", dto.MatchId, title, dto.Reason);

        // Итоговые очки обоих игроков — по партиям, которые проверил сервер.
        PlayerResult? mine = dto.Players?.FirstOrDefault(r => string.Equals(r.Nick, _myNick, StringComparison.OrdinalIgnoreCase));
        PlayerResult? theirs = dto.Players?.FirstOrDefault(r => !string.Equals(r.Nick, _myNick, StringComparison.OrdinalIgnoreCase));
        string scores = mine != null && theirs != null
            ? Loc.Format("Duel.ResultScores", mine.Score, theirs.Score)
            : "";

        ShowOverlay(title, scores + ErrorTexts.ForReason(dto.Reason), showClose: true);
        SurrenderButton.IsEnabled = false;
        _input.Reset();
    }

    // ================================================================== клавиатура

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_input.Press(e.Key))   // автоповтор Windows игнорируем: повтор делает InputRepeater
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            AskSurrender();
            return;
        }

        if (_input.IsPauseKey(e.Key))   // в дуэли паузы нет
        {
            e.Handled = true;
            return;
        }

        if (!_started || _result != null || _connectionLost || _session.Own.IsFinished)
        {
            e.Handled = true;
            return;
        }

        if (_input.TryQueue(e.Key))
            e.Handled = true;
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        _input.Release(e.Key);
        e.Handled = true;
    }

    // ================================================================== выход из матча

    private void Surrender_Click(object sender, RoutedEventArgs e) => AskSurrender();

    private async void AskSurrender()
    {
        if (_result != null || _connectionLost) return;

        MessageBoxResult answer = MessageBox.Show(
            this, Loc.Get("Duel.SurrenderQuestion"), Loc.Get("Duel.Title"),
            MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes || _result != null) return;

        try
        {
            await _connection.LeaveMatchAsync(_match.MatchId);   // результат придёт обычным сообщением MatchEnded
        }
        catch (Exception ex)
        {
            NetLog.Warning(ex, "Не удалось сообщить о сдаче");
        }
    }

    // Закрыли окно посреди матча — это то же самое, что сдаться.
    private void LeaveIfStillPlaying()
    {
        if (_result != null || _connectionLost) return;

        _ = _connection.LeaveMatchAsync(_match.MatchId).ContinueWith(
            t => NetLog.Warning(t.Exception, "Не удалось сообщить о выходе из матча"),
            TaskContinuationOptions.OnlyOnFaulted);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
