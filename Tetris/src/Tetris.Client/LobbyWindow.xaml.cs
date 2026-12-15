using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using Tetris.Client.Localization;
using Tetris.Client.Net;
using Tetris.Common.Validation;
using Tetris.Contracts;

namespace Tetris.Client;

/// <summary>Строка списка лобби.</summary>
public sealed class LobbyItem
{
    public LobbyItem(LobbyInfo info) => Info = info;

    public LobbyInfo Info { get; }

    public string Display =>
        Loc.Format("Lobby.Item", Info.HostName, FormatTime(Info.Settings.TimeLimitSeconds),
            Info.Settings.LinesPerLevel, Info.Settings.StartLevel);

    /// <summary>Форматирует длительность матча с учётом языка интерфейса.</summary>
    public static string FormatTime(int seconds) => seconds % 60 == 0
        ? Loc.Format("Lobby.TimeMinutes", seconds / 60)
        : Loc.Format("Lobby.TimeSeconds", seconds);
}

/// <summary>
/// Список лобби. Окно живёт в одном из состояний, и от состояния зависит, какие кнопки доступны:
/// Browsing — можно выбрать лобби и войти или создать своё; Hosting — своё лобби создано, список заблокирован,
/// доступна только «Отмена»; InMatch — идёт игра.
/// </summary>
public partial class LobbyWindow : Window
{
    private enum UiState { Disconnected, Connecting, Browsing, Hosting, InMatch }

    private static ILogger NetLog => Log.ForContext("SourceContext", "Tetris.Client.Net");

    private readonly AppState _app;
    private readonly ObservableCollection<LobbyItem> _lobbies = new();
    private IGameConnection? _connection;
    private UiState _state = UiState.Disconnected;
    private string _nick = "";

    public LobbyWindow(AppState app)
    {
        _app = app;
        InitializeComponent();

        ServerBox.Text = app.Settings.ServerUrl;
        NickBox.Text = app.Settings.Nickname;
        LobbyList.ItemsSource = _lobbies;

        UpdateUi();
        Closed += async (_, _) => await DisconnectAsync();
    }

    // ================================================================== подключение

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";

        string nick = NickBox.Text.Trim();
        var nickCheck = NicknameValidator.Validate(nick);   // быстрая проверка на клиенте; сервер всё равно проверит сам
        if (!nickCheck.IsValid)
        {
            ErrorText.Text = string.Join(" ", nickCheck.Errors);
            return;
        }

        if (!Uri.TryCreate(ServerBox.Text.Trim(), UriKind.Absolute, out Uri? serverUri)
            || (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
        {
            ErrorText.Text = Loc.Get("Lobby.BadServerUrl");
            return;
        }

        SetState(UiState.Connecting);
        var connection = new SignalRGameConnection();
        try
        {
            Subscribe(connection);
            await connection.ConnectAsync(serverUri, CancellationToken.None);

            LoginResult login = await connection.LoginAsync(nick);
            if (!login.Ok)
            {
                NetLog.Warning("Сервер отклонил вход {Nick}: {Error}", nick, login.Error);
                ErrorText.Text = ErrorTexts.ForError(login.Error);
                if (login.Error == ErrorCodes.InvalidNickname)
                {
                    var local = NicknameValidator.Validate(nick);
                    if (!local.IsValid)
                        ErrorText.Text += " " + string.Join(" ", local.Errors);
                }
                await connection.DisposeAsync();
                SetState(UiState.Disconnected);
                return;
            }

            _connection = connection;
            _nick = nick;
            _lobbies.Clear();
            foreach (LobbyInfo lobby in login.Lobbies)
                _lobbies.Add(new LobbyItem(lobby));

            NetLog.Information("Подключились к {Server} как {Nick}, лобби в списке: {Count}", serverUri, nick, _lobbies.Count);
            SetState(UiState.Browsing);
        }
        catch (Exception ex)
        {
            NetLog.Warning(ex, "Не удалось подключиться к {Server}", serverUri);
            ErrorText.Text = Loc.Format("Lobby.ConnectFailed", ex.Message);
            await connection.DisposeAsync();
            SetState(UiState.Disconnected);
        }
    }

    // События приходят из фоновых потоков — переносим их в поток интерфейса.
    private void Subscribe(IGameConnection connection)
    {
        connection.LobbyAdded += info => Dispatcher.BeginInvoke(new Action(() => OnLobbyAdded(info)));
        connection.LobbyRemoved += id => Dispatcher.BeginInvoke(new Action(() => OnLobbyRemoved(id)));
        connection.MatchStarted += dto => Dispatcher.BeginInvoke(new Action(() => OnMatchStarted(dto)));
        connection.ConnectionLost += reason => Dispatcher.BeginInvoke(new Action(() => OnConnectionLost(reason)));
    }

    private async Task DisconnectAsync()
    {
        IGameConnection? connection = _connection;
        _connection = null;
        if (connection != null)
            await connection.DisposeAsync();
    }

    // ================================================================== события сервера

    private void OnLobbyAdded(LobbyInfo info)
    {
        if (_lobbies.Any(l => l.Info.Id == info.Id)) return;
        _lobbies.Add(new LobbyItem(info));
        UpdateUi();
    }

    private void OnLobbyRemoved(Guid id)
    {
        // Если исчезло выбранное лобби, ListBox сам снимает выбор, а кнопка «Присоединиться» гаснет в UpdateUi.
        LobbyItem? item = _lobbies.FirstOrDefault(l => l.Info.Id == id);
        if (item != null) _lobbies.Remove(item);
        UpdateUi();
    }

    private void OnMatchStarted(MatchStartedDto dto)
    {
        if (_connection == null || _state == UiState.InMatch) return;   // повторное событие не должно открыть второе окно

        NetLog.Information("Матч {MatchId} начался, соперник {Opponent}", dto.MatchId, dto.Opponent);
        SetState(UiState.InMatch);

        // Окно лобби само открыто как модальное (ShowDialog из меню). Вызов Hide() у такого окна завершает
        // ShowDialog у родителя: меню появлялось заново, а после матча лобби показывалось ещё раз — окна дублировались.
        // Поэтому лобби не прячем: окно дуэли просто открывается поверх него.
        new DuelWindow(_app, _connection, dto, _nick) { Owner = this }.ShowDialog();

        // Соединение могло оборваться во время матча — тогда состояние уже Disconnected.
        if (_connection != null)
            SetState(UiState.Browsing);
    }

    private void OnConnectionLost(string reason)
    {
        NetLog.Warning("Соединение потеряно: {Reason}", reason);
        _connection = null;
        _lobbies.Clear();
        ErrorText.Text = Loc.Format("Lobby.ConnectionLost", reason);
        SetState(UiState.Disconnected);
    }

    // ================================================================== кнопки

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        if (_connection == null) return;

        var dialog = new CreateLobbyWindow { Owner = this };
        if (dialog.ShowDialog() != true) return;

        ErrorText.Text = "";
        CommandResult result = await _connection.CreateLobbyAsync(dialog.Settings);

        if (!result.Ok)
            ErrorText.Text = ErrorTexts.ForError(result.Error);
        else if (_state != UiState.InMatch)   // матч мог начаться раньше, чем пришёл ответ
            SetState(UiState.Hosting);
    }

    private async void Join_Click(object sender, RoutedEventArgs e)
    {
        if (_connection == null || LobbyList.SelectedItem is not LobbyItem item) return;

        ErrorText.Text = "";
        JoinButton.IsEnabled = false;   // защита от двойного нажатия

        CommandResult result = await _connection.JoinLobbyAsync(item.Info.Id);
        if (!result.Ok)
            ErrorText.Text = ErrorTexts.ForError(result.Error);

        UpdateUi();                      // при успехе дальше придёт MatchStarted
    }

    private async void CancelLobby_Click(object sender, RoutedEventArgs e)
    {
        if (_connection == null) return;

        CommandResult result = await _connection.CancelLobbyAsync();

        if (!result.Ok && result.Error != ErrorCodes.NoLobby)
            ErrorText.Text = ErrorTexts.ForError(result.Error);
        else if (_state != UiState.InMatch)
            SetState(UiState.Browsing);
    }

    private void LobbyList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateUi();

    private void Back_Click(object sender, RoutedEventArgs e) => Close();

    // ================================================================== состояние окна

    private void SetState(UiState state)
    {
        _state = state;
        if (state == UiState.Hosting)
            LobbyList.SelectedItem = null;   // в режиме ожидания выбрать лобби из списка нельзя
        UpdateUi();
    }

    private void UpdateUi()
    {
        ServerBox.IsEnabled = _state == UiState.Disconnected;
        NickBox.IsEnabled = _state == UiState.Disconnected;
        ConnectButton.IsEnabled = _state == UiState.Disconnected;

        LobbyList.IsEnabled = _state == UiState.Browsing;
        CreateButton.IsEnabled = _state == UiState.Browsing;
        JoinButton.IsEnabled = _state == UiState.Browsing && LobbyList.SelectedItem != null;
        CancelButton.Visibility = _state == UiState.Hosting ? Visibility.Visible : Visibility.Collapsed;

        StatusText.Text = _state switch
        {
            UiState.Disconnected => Loc.Get("Lobby.Status.Disconnected"),
            UiState.Connecting => Loc.Get("Lobby.Status.Connecting"),
            UiState.Browsing => _lobbies.Count == 0
                ? Loc.Get("Lobby.Status.NoLobbies")
                : Loc.Format("Lobby.Status.Browsing", _nick),
            UiState.Hosting => Loc.Get("Lobby.Status.Hosting"),
            UiState.InMatch => Loc.Get("Lobby.Status.InMatch"),
            _ => "",
        };
    }
}
