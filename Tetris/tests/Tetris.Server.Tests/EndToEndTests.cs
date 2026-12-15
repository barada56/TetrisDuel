using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tetris.Contracts;
using Tetris.Core;
using Tetris.Duel;
using Xunit;

namespace Tetris.Server.Tests;

/// <summary>
/// Сквозные тесты: настоящий сервер (Kestrel + SignalR) поднимается внутри теста,
/// а клиент разговаривает с ним по настоящему протоколу SignalR (JSON поверх WebSocket).
/// Так проверяется всё, что не видно из модульных тестов: имена полей JSON, привязка аргументов, группы рассылки.
/// </summary>
internal sealed class TestServer : IAsyncDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "tetris-e2e-" + Guid.NewGuid().ToString("N"));

    public WebApplication App { get; private set; } = null!;

    public Uri BaseUri { get; private set; } = null!;

    public static async Task<TestServer> StartAsync(Dictionary<string, string?>? overrides = null)
    {
        var server = new TestServer();
        Directory.CreateDirectory(server._directory);

        var settings = new Dictionary<string, string?>
        {
            ["Server:StatsFile"] = Path.Combine(server._directory, "stats.json"),
            ["Server:Match:CountdownMs"] = "0",
            ["Server:Match:AheadToleranceTicks"] = "100000",
        };
        foreach (var pair in overrides ?? new()) settings[pair.Key] = pair.Value;

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Logging.ClearProviders();
        builder.Services.AddTetrisServer(builder.Configuration);

        server.App = builder.Build();
        server.App.MapTetrisServer();
        await server.App.StartAsync();

        string address = server.App.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();
        server.BaseUri = new Uri(address);
        return server;
    }

    public async ValueTask DisposeAsync()
    {
        await App.StopAsync();
        await App.DisposeAsync();
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { /* не критично */ }
    }
}

/// <summary>Минимальный клиент протокола SignalR (JSON): рукопожатие, вызовы методов и события.</summary>
internal sealed class RawHubClient : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<string, Channel<JsonElement[]>> _events = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly TaskCompletionSource _handshake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _nextId;
    private Task _receiver = Task.CompletedTask;

    public static async Task<RawHubClient> ConnectAsync(Uri baseUri)
    {
        var client = new RawHubClient();
        var uri = new UriBuilder(baseUri) { Scheme = "ws", Path = ProtocolInfo.HubPath }.Uri;

        using var cts = new CancellationTokenSource(Timeout);
        await client._socket.ConnectAsync(uri, cts.Token);
        client._receiver = Task.Run(client.ReceiveLoopAsync);

        await client.SendTextAsync("{\"protocol\":\"json\",\"version\":1}");
        await client._handshake.Task.WaitAsync(Timeout);
        return client;
    }

    /// <summary>Вызывает метод хаба и возвращает результат (JSON).</summary>
    public async Task<JsonElement> InvokeAsync(string method, params object[] arguments)
    {
        string id = Interlocked.Increment(ref _nextId).ToString();
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = completion;

        await SendTextAsync(JsonSerializer.Serialize(
            new { type = 1, invocationId = id, target = method, arguments }, Json));
        return await completion.Task.WaitAsync(Timeout);
    }

    /// <summary>Ждёт событие от сервера (например, MatchStarted) и возвращает его аргументы.</summary>
    public async Task<JsonElement[]> WaitForAsync(string target)
        => await Channel(target).Reader.ReadAsync().AsTask().WaitAsync(Timeout);

    /// <summary>Есть ли уже принятое, но ещё не прочитанное событие.</summary>
    public bool HasEvent(string target) => Channel(target).Reader.TryPeek(out _);

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_socket.State == WebSocketState.Open)
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
        catch (Exception) { /* соединение уже закрыто */ }

        _socket.Dispose();
    }

    private Channel<JsonElement[]> Channel(string target)
        => _events.GetOrAdd(target, _ => System.Threading.Channels.Channel.CreateUnbounded<JsonElement[]>());

    private async Task SendTextAsync(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text + "\u001e");
        await _sendLock.WaitAsync();
        try { await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None); }
        finally { _sendLock.Release(); }
    }

    private async Task ReceiveLoopAsync()
    {
        var buffer = new byte[16 * 1024];
        var pending = new MemoryStream();
        try
        {
            while (_socket.State == WebSocketState.Open)
            {
                var received = await _socket.ReceiveAsync(buffer, CancellationToken.None);
                if (received.MessageType == WebSocketMessageType.Close) break;

                pending.Write(buffer, 0, received.Count);
                byte[] data = pending.ToArray();
                int start = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    if (data[i] != 0x1E) continue;
                    Handle(Encoding.UTF8.GetString(data, start, i - start));
                    start = i + 1;
                }
                pending.SetLength(0);
                pending.Write(data, start, data.Length - start);
            }
        }
        catch (Exception) { /* соединение закрыто */ }
        finally
        {
            foreach (var call in _pending.Values) call.TrySetException(new IOException("Соединение закрыто"));
        }
    }

    private void Handle(string message)
    {
        using var document = JsonDocument.Parse(message);
        var root = document.RootElement;

        if (!root.TryGetProperty("type", out var typeElement))
        {
            _handshake.TrySetResult();        // ответ на рукопожатие: {} (или {"error": ...})
            return;
        }

        switch (typeElement.GetInt32())
        {
            case 1:                           // вызов клиента сервером
                var args = root.GetProperty("arguments").EnumerateArray().Select(a => a.Clone()).ToArray();
                Channel(root.GetProperty("target").GetString()!).Writer.TryWrite(args);
                break;

            case 3:                           // результат нашего вызова
                string id = root.GetProperty("invocationId").GetString()!;
                if (!_pending.TryRemove(id, out var completion)) break;
                if (root.TryGetProperty("error", out var error))
                    completion.TrySetException(new InvalidOperationException(error.GetString()));
                else if (root.TryGetProperty("result", out var result))
                    completion.TrySetResult(result.Clone());
                else
                    completion.TrySetResult(default);
                break;
        }
    }
}

public class EndToEndTests
{
    private static bool Ok(JsonElement result) => result.GetProperty("ok").GetBoolean();

    private static string? Error(JsonElement result)
        => result.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

    private static GameSettings SettingsFrom(JsonElement e)
        => new(e.GetProperty("linesPerLevel").GetInt32(), e.GetProperty("startLevel").GetInt32(),
               e.GetProperty("timeLimitSeconds").GetInt32());

    [Fact]
    public async Task Login_IsValidatedOverTheWire()
    {
        await using var server = await TestServer.StartAsync();
        await using var a = await RawHubClient.ConnectAsync(server.BaseUri);
        await using var b = await RawHubClient.ConnectAsync(server.BaseUri);

        var bad = await a.InvokeAsync("Login", "bad nick!");
        Assert.False(Ok(bad));
        Assert.Equal(ErrorCodes.InvalidNickname, Error(bad));
        Assert.True(bad.GetProperty("details").GetArrayLength() > 0);

        Assert.True(Ok(await a.InvokeAsync("Login", "Alice")));
        Assert.Equal(ErrorCodes.NicknameTaken, Error(await b.InvokeAsync("Login", "alice")));
        Assert.Equal(ErrorCodes.AlreadyLoggedIn, Error(await a.InvokeAsync("Login", "Other")));
    }

    [Fact]
    public async Task Commands_RequireLogin()
    {
        await using var server = await TestServer.StartAsync();
        await using var a = await RawHubClient.ConnectAsync(server.BaseUri);

        var result = await a.InvokeAsync("CreateLobby", GameSettings.DefaultDuel);
        Assert.False(Ok(result));
        Assert.Equal(ErrorCodes.NotLoggedIn, Error(result));
    }

    [Fact]
    public async Task FullFlow_Lobby_Match_Result_Leaderboard()
    {
        await using var server = await TestServer.StartAsync();
        await using var alice = await RawHubClient.ConnectAsync(server.BaseUri);
        await using var bob = await RawHubClient.ConnectAsync(server.BaseUri);

        Assert.True(Ok(await alice.InvokeAsync("Login", "Alice")));
        var bobLogin = await bob.InvokeAsync("Login", "Bob");
        Assert.True(Ok(bobLogin));
        Assert.Equal(0, bobLogin.GetProperty("lobbies").GetArrayLength());

        // Алиса создаёт лобби — Боб видит его в списке.
        var settings = new GameSettings(LinesPerLevel: 5, StartLevel: 2, TimeLimitSeconds: 120);
        Assert.True(Ok(await alice.InvokeAsync("CreateLobby", settings)));
        var added = (await bob.WaitForAsync(HubEvents.LobbyAdded))[0];
        Assert.Equal("Alice", added.GetProperty("hostName").GetString());
        Assert.Equal(settings, SettingsFrom(added.GetProperty("settings")));
        var lobbyId = added.GetProperty("id").GetGuid();

        // Боб заходит — лобби исчезает у всех, у обоих начинается один и тот же матч.
        Assert.True(Ok(await bob.InvokeAsync("JoinLobby", lobbyId)));
        Assert.Equal(lobbyId, (await alice.WaitForAsync(HubEvents.LobbyRemoved))[0].GetGuid());
        Assert.Equal(lobbyId, (await bob.WaitForAsync(HubEvents.LobbyRemoved))[0].GetGuid());

        var forAlice = (await alice.WaitForAsync(HubEvents.MatchStarted))[0];
        var forBob = (await bob.WaitForAsync(HubEvents.MatchStarted))[0];
        Assert.Equal(forAlice.GetProperty("matchId").GetGuid(), forBob.GetProperty("matchId").GetGuid());
        Assert.Equal(forAlice.GetProperty("seed").GetUInt64(), forBob.GetProperty("seed").GetUInt64());
        Assert.Equal("Bob", forAlice.GetProperty("opponent").GetString());
        Assert.Equal("Alice", forBob.GetProperty("opponent").GetString());
        Assert.Equal(settings, SettingsFrom(forAlice.GetProperty("settings")));

        Guid matchId = forAlice.GetProperty("matchId").GetGuid();
        ulong seed = forAlice.GetProperty("seed").GetUInt64();

        // Алиса быстро заполняет поле и проигрывает с небольшим счётом, Боб играет аккуратно и набирает больше.
        var lost = Player.PlayUntilGameOver(seed, settings);
        var better = Player.Spread(seed, settings, untilScoreAbove: lost.Score);
        Assert.True(lost.GameOver && !better.GameOver && better.Score > lost.Score);

        Assert.True(Ok(await alice.InvokeAsync("SendInputs", matchId, lost.UpToTick, lost.Inputs)));
        Assert.False(alice.HasEvent(HubEvents.MatchEnded));      // у Боба очков пока не больше
        Assert.True(Ok(await bob.InvokeAsync("SendInputs", matchId, better.UpToTick, better.Inputs)));

        // Боб получил вводы Алисы, чтобы показать её доску.
        var relayed = (await bob.WaitForAsync(HubEvents.OpponentInputs))[0];
        Assert.Equal(lost.UpToTick, relayed.GetProperty("upToTick").GetInt32());
        Assert.Equal(lost.Inputs.Length, relayed.GetProperty("inputs").GetArrayLength());
        Assert.Equal(lost.Inputs[0].Tick, relayed.GetProperty("inputs")[0].GetProperty("t").GetInt32());

        // Результат приходит обоим — вместе с итоговыми очками.
        foreach (var client in new[] { alice, bob })
        {
            var ended = (await client.WaitForAsync(HubEvents.MatchEnded))[0];
            Assert.Equal("Bob", ended.GetProperty("winner").GetString());
            Assert.Equal(EndReasons.GameOver, ended.GetProperty("reason").GetString());
            Assert.Equal(matchId, ended.GetProperty("matchId").GetGuid());

            var players = ended.GetProperty("players");
            Assert.Equal(2, players.GetArrayLength());
            Assert.Equal(lost.Score, players[0].GetProperty("score").GetInt64());
            Assert.Equal(better.Score, players[1].GetProperty("score").GetInt64());
        }

        // Статистика и REST.
        using var http = new HttpClient { BaseAddress = server.BaseUri };
        using var board = JsonDocument.Parse(await http.GetStringAsync("/api/leaderboard"));
        Assert.Equal("Bob", board.RootElement[0].GetProperty("nick").GetString());
        Assert.Equal(1, board.RootElement[0].GetProperty("wins").GetInt32());

        var viaHub = await bob.InvokeAsync("GetLeaderboard", 10);
        Assert.Equal("Bob", viaHub[0].GetProperty("nick").GetString());

        using var health = JsonDocument.Parse(await http.GetStringAsync("/health"));
        Assert.Equal("ok", health.RootElement.GetProperty("status").GetString());

        // После матча оба снова свободны.
        Assert.True(Ok(await alice.InvokeAsync("CreateLobby", GameSettings.DefaultDuel)));
    }

    [Fact]
    public async Task Disconnect_DuringAMatch_GivesTheWinToTheOther()
    {
        await using var server = await TestServer.StartAsync();
        await using var alice = await RawHubClient.ConnectAsync(server.BaseUri);
        var bob = await RawHubClient.ConnectAsync(server.BaseUri);

        await alice.InvokeAsync("Login", "Alice");
        await bob.InvokeAsync("Login", "Bob");
        await alice.InvokeAsync("CreateLobby", GameSettings.DefaultDuel);
        var lobbyId = (await bob.WaitForAsync(HubEvents.LobbyAdded))[0].GetProperty("id").GetGuid();
        await bob.InvokeAsync("JoinLobby", lobbyId);
        await alice.WaitForAsync(HubEvents.MatchStarted);

        await bob.DisposeAsync();                      // Боб «закрыл программу»

        var ended = (await alice.WaitForAsync(HubEvents.MatchEnded))[0];
        Assert.Equal("Alice", ended.GetProperty("winner").GetString());
        Assert.Equal(EndReasons.Disconnected, ended.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task HostLeaving_RemovesTheLobbyForEveryone()
    {
        await using var server = await TestServer.StartAsync();
        await using var watcher = await RawHubClient.ConnectAsync(server.BaseUri);
        var host = await RawHubClient.ConnectAsync(server.BaseUri);

        await watcher.InvokeAsync("Login", "Watcher");
        await host.InvokeAsync("Login", "Host");
        await host.InvokeAsync("CreateLobby", GameSettings.DefaultDuel);
        var lobbyId = (await watcher.WaitForAsync(HubEvents.LobbyAdded))[0].GetProperty("id").GetGuid();

        await host.DisposeAsync();

        Assert.Equal(lobbyId, (await watcher.WaitForAsync(HubEvents.LobbyRemoved))[0].GetGuid());
    }

    [Fact]
    public async Task Cheater_IsRejectedAndDisqualified()
    {
        await using var server = await TestServer.StartAsync(new()
        {
            ["Server:Match:AheadToleranceTicks"] = "60",
            ["Server:Match:MaxViolations"] = "2",
        });
        await using var alice = await RawHubClient.ConnectAsync(server.BaseUri);
        await using var bob = await RawHubClient.ConnectAsync(server.BaseUri);

        await alice.InvokeAsync("Login", "Alice");
        await bob.InvokeAsync("Login", "Bob");
        await alice.InvokeAsync("CreateLobby", GameSettings.DefaultDuel);
        var lobbyId = (await bob.WaitForAsync(HubEvents.LobbyAdded))[0].GetProperty("id").GetGuid();
        await bob.InvokeAsync("JoinLobby", lobbyId);
        Guid matchId = (await alice.WaitForAsync(HubEvents.MatchStarted))[0].GetProperty("matchId").GetGuid();

        // «Я прожил 250 тиков за долю секунды» (пакет допустимого размера, но опережает серверные часы).
        var first = await alice.InvokeAsync("SendInputs", matchId, 250, Array.Empty<InputDto>());
        Assert.False(Ok(first));
        Assert.Equal(ErrorCodes.TickTooFarAhead, Error(first));
        Assert.False(Ok(await alice.InvokeAsync("SendInputs", matchId, 250, Array.Empty<InputDto>())));

        var ended = (await bob.WaitForAsync(HubEvents.MatchEnded))[0];
        Assert.Equal("Bob", ended.GetProperty("winner").GetString());
        Assert.Equal(EndReasons.ProtocolViolation, ended.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task SilentPlayers_AreDecidedByTheWatchdog()
    {
        await using var server = await TestServer.StartAsync(new() { ["Server:Match:SilenceTimeoutSeconds"] = "1" });
        await using var alice = await RawHubClient.ConnectAsync(server.BaseUri);
        await using var bob = await RawHubClient.ConnectAsync(server.BaseUri);

        await alice.InvokeAsync("Login", "Alice");
        await bob.InvokeAsync("Login", "Bob");
        await alice.InvokeAsync("CreateLobby", GameSettings.DefaultDuel);
        var lobbyId = (await bob.WaitForAsync(HubEvents.LobbyAdded))[0].GetProperty("id").GetGuid();
        await bob.InvokeAsync("JoinLobby", lobbyId);
        Guid matchId = (await alice.WaitForAsync(HubEvents.MatchStarted))[0].GetProperty("matchId").GetGuid();

        // Боб подаёт признаки жизни, Алиса молчит.
        for (int tick = 10; tick <= 40; tick += 10)
        {
            await bob.InvokeAsync("SendInputs", matchId, tick, Array.Empty<InputDto>());
            await Task.Delay(300);
        }

        var ended = (await bob.WaitForAsync(HubEvents.MatchEnded))[0];
        Assert.Equal("Bob", ended.GetProperty("winner").GetString());
        Assert.Equal(EndReasons.Timeout, ended.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task TwoDuelSessions_PlayThroughTheRealServer_AndMirrorsMatchTheRealGames()
    {
        await using var server = await TestServer.StartAsync();
        await using var alice = await RawHubClient.ConnectAsync(server.BaseUri);
        await using var bob = await RawHubClient.ConnectAsync(server.BaseUri);

        await alice.InvokeAsync("Login", "Alice");
        await bob.InvokeAsync("Login", "Bob");
        await alice.InvokeAsync("CreateLobby", new GameSettings(5, 1, 120));
        var lobbyId = (await bob.WaitForAsync(HubEvents.LobbyAdded))[0].GetProperty("id").GetGuid();
        await bob.InvokeAsync("JoinLobby", lobbyId);

        DuelSession Create(JsonElement started) => new(
            started.GetProperty("matchId").GetGuid(),
            started.GetProperty("seed").GetUInt64(),
            SettingsFrom(started.GetProperty("settings")),
            started.GetProperty("opponent").GetString()!);

        var a = Create((await alice.WaitForAsync(HubEvents.MatchStarted))[0]);
        var b = Create((await bob.WaitForAsync(HubEvents.MatchStarted))[0]);
        Assert.Equal(a.MatchId, b.MatchId);

        // Оба играют по 600 тиков: двигают и поворачивают фигуры, иногда роняют их.
        var rnd = new Random(3);
        var moves = new[] { PlayerAction.MoveLeft, PlayerAction.MoveRight, PlayerAction.RotateCW, PlayerAction.RotateCCW, PlayerAction.Hold };
        for (int tick = 0; tick < 600; tick++)
        {
            foreach (var (session, client) in new[] { (a, alice), (b, bob) })
            {
                var actions = new List<PlayerAction>();
                if (rnd.Next(3) == 0) actions.Add(moves[rnd.Next(moves.Length)]);
                if (tick % 50 == 49) actions.Add(PlayerAction.HardDrop);
                session.Tick(actions);

                if (session.IsBatchDue)
                {
                    var batch = session.TakeBatch()!;
                    Assert.True(Ok(await client.InvokeAsync("SendInputs", session.MatchId, batch.UpToTick, batch.Inputs)));
                }
            }
        }
        foreach (var (session, client) in new[] { (a, alice), (b, bob) })
        {
            var last = session.TakeBatch();
            if (last != null)
                Assert.True(Ok(await client.InvokeAsync("SendInputs", session.MatchId, last.UpToTick, last.Inputs)));
        }
        Assert.False(a.Own.IsGameOver || b.Own.IsGameOver);       // сценарий выбран так, чтобы никто не проиграл

        // Каждый получает вводы соперника от сервера и проигрывает их.
        async Task Drain(RawHubClient client, DuelSession session, int expectedProgress)
        {
            while (session.Opponent.Progress < expectedProgress)
            {
                var args = await client.WaitForAsync(HubEvents.OpponentInputs);
                var dto = JsonSerializer.Deserialize<OpponentInputsDto>(args[0].GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                session.ApplyOpponent(dto!);
            }
        }
        await Drain(bob, b, a.Own.TickCount);
        await Drain(alice, a, b.Own.TickCount);

        // Зеркало — точная копия настоящей игры соперника.
        void AssertSame(GameState real, BatchSimulator mirror)
        {
            Assert.Equal(real.TickCount, mirror.Progress);
            Assert.Equal(real.Score, mirror.State.Score);
            Assert.Equal(real.Lines, mirror.State.Lines);
            Assert.Equal(real.PiecesLocked, mirror.State.PiecesLocked);
            Assert.Equal(real.CurrentView, mirror.State.CurrentView);
            for (int y = 0; y < 20; y++)
                for (int x = 0; x < GameState.Width; x++)
                    Assert.Equal(real.GetCell(x, y), mirror.State.GetCell(x, y));
        }
        AssertSame(a.Own, b.Opponent);
        AssertSame(b.Own, a.Opponent);
        Assert.True(a.Own.PiecesLocked > 0);                      // проверка не на пустом поле
    }
}
