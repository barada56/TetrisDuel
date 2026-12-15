using Microsoft.Extensions.Logging.Abstractions;
using Tetris.Contracts;
using Tetris.Core;
using Tetris.Server.Matches;
using Xunit;

namespace Tetris.Server.Tests;

public class GameServiceTests
{
    private sealed class Env
    {
        public FakeNotifier Notifier = new();
        public FakeAudit Audit = new();
        public InMemoryStats Stats = new();
        public ManualTime Time = new();
        public MatchOptions Options = new() { CountdownMs = 0, AheadToleranceTicks = 100000, SilenceTimeoutSeconds = 5 };
        public GameService Service;

        public Env()
        {
            Service = new GameService(Notifier, Stats, Audit, Time, Options, NullLoggerFactory.Instance);
        }

        public void Login(string connection, string nick)
            => Assert.True(Service.Login(connection, nick).Ok);

        /// <summary>Два игрока вошли, первый создал лобби, второй зашёл: матч идёт.</summary>
        public async Task<MatchStartedDto> StartMatch(string hostConn = "c1", string host = "Alice", string guestConn = "c2", string guest = "Bob")
        {
            Login(hostConn, host);
            Login(guestConn, guest);
            Assert.True((await Service.CreateLobbyAsync(hostConn, GameSettings.DefaultDuel)).Ok);
            var lobby = Service.GetLobbies().Single();
            Assert.True((await Service.JoinLobbyAsync(guestConn, lobby.Id)).Ok);
            return Notifier.MatchStarted.First(m => m.Connection == hostConn).Dto;
        }
    }

    // ------------------------------------------------------------------ вход

    [Fact]
    public void Login_AcceptsAValidNickname()
    {
        var env = new Env();
        var result = env.Service.Login("c1", "Vitalii");
        Assert.True(result.Ok);
        Assert.Equal(0, result.Lobbies.Length);
        Assert.True(env.Audit.Has("Vitalii", "login", true));
    }

    [Fact]
    public void Login_RejectsBadNicknames_WithDetails()
    {
        var env = new Env();
        foreach (var nick in new[] { "", "ab", "bad nick", "name!", new string('x', 40) })
        {
            var result = env.Service.Login("c1", nick);
            Assert.False(result.Ok);
            Assert.Equal(ErrorCodes.InvalidNickname, result.Error);
            Assert.True(result.Details.Length > 0);
        }
        Assert.True(env.Audit.Has("ab", "login", false));
    }

    [Fact]
    public void Login_NullNickname_IsRejected()
    {
        var env = new Env();
        Assert.Equal(ErrorCodes.InvalidNickname, env.Service.Login("c1", null).Error);
    }

    [Fact]
    public void Login_NicknameMustBeUnique_IgnoringCase()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        Assert.Equal(ErrorCodes.NicknameTaken, env.Service.Login("c2", "ALICE").Error);
    }

    [Fact]
    public void Login_TwiceOnTheSameConnection_IsRejected()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        Assert.Equal(ErrorCodes.AlreadyLoggedIn, env.Service.Login("c1", "Other").Error);
    }

    [Fact]
    public void NicknameIsFreedAfterDisconnect()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        env.Service.DisconnectedAsync("c1").GetAwaiter().GetResult();
        Assert.True(env.Service.Login("c2", "Alice").Ok);
        Assert.True(env.Audit.Has("Alice", "logout", true));
    }

    [Fact]
    public async Task EverythingRequiresLogin()
    {
        var env = new Env();
        Assert.Equal(ErrorCodes.NotLoggedIn, (await env.Service.CreateLobbyAsync("x", GameSettings.DefaultDuel)).Error);
        Assert.Equal(ErrorCodes.NotLoggedIn, (await env.Service.CancelLobbyAsync("x")).Error);
        Assert.Equal(ErrorCodes.NotLoggedIn, (await env.Service.JoinLobbyAsync("x", Guid.NewGuid())).Error);
        Assert.Equal(ErrorCodes.NotLoggedIn, (await env.Service.SendInputsAsync("x", Guid.NewGuid(), 1, Array.Empty<InputDto>())).Error);
        Assert.Equal(ErrorCodes.NotLoggedIn, (await env.Service.LeaveMatchAsync("x", Guid.NewGuid())).Error);
    }

    // ------------------------------------------------------------------ лобби

    [Fact]
    public async Task CreatedLobby_AppearsInTheListAndIsAnnounced()
    {
        var env = new Env();
        env.Login("c1", "Alice");

        var result = await env.Service.CreateLobbyAsync("c1", new GameSettings(5, 3, 60));
        Assert.True(result.Ok);

        var lobby = env.Service.GetLobbies().Single();
        Assert.Equal("Alice", lobby.HostName);
        Assert.Equal(new GameSettings(5, 3, 60), lobby.Settings);
        Assert.Equal(1, env.Notifier.LobbiesAdded.Count);
        Assert.True(env.Audit.Has("Alice", "lobby_created", true));
    }

    [Fact]
    public async Task NewPlayer_SeesExistingLobbiesAtLogin()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel);

        var result = env.Service.Login("c2", "Bob");
        Assert.Equal(1, result.Lobbies.Length);
    }

    [Fact]
    public async Task InvalidSettings_AreRejected()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        Assert.Equal(ErrorCodes.InvalidSettings, (await env.Service.CreateLobbyAsync("c1", new GameSettings(7, 1))).Error);
        Assert.Equal(ErrorCodes.InvalidSettings, (await env.Service.CreateLobbyAsync("c1", default)).Error);
        Assert.Equal(ErrorCodes.InvalidSettings, (await env.Service.CreateLobbyAsync("c1", new GameSettings(10, 1))).Error);   // дуэль без лимита времени
        Assert.Equal(0, env.Service.GetLobbies().Count);
    }

    [Fact]
    public async Task OnlyOneLobbyPerPlayer()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        Assert.True((await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel)).Ok);
        Assert.Equal(ErrorCodes.InvalidState, (await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel)).Error);
        Assert.Equal(1, env.Service.GetLobbies().Count);
    }

    [Fact]
    public async Task CancelRemovesTheLobby_AndAllowsCreatingAnother()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel);
        var id = env.Service.GetLobbies().Single().Id;

        Assert.True((await env.Service.CancelLobbyAsync("c1")).Ok);
        Assert.Equal(0, env.Service.GetLobbies().Count);
        Assert.Equal(id, env.Notifier.LobbiesRemoved.Single());
        Assert.Equal(ErrorCodes.NoLobby, (await env.Service.CancelLobbyAsync("c1")).Error);
        Assert.True((await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel)).Ok);
    }

    [Fact]
    public async Task JoiningStartsAMatch_AndRemovesTheLobby()
    {
        var env = new Env();
        var started = await env.StartMatch();

        Assert.Equal(0, env.Service.GetLobbies().Count);
        Assert.Equal(1, env.Notifier.LobbiesRemoved.Count);

        var host = env.Notifier.MatchStarted.Single(m => m.Connection == "c1").Dto;
        var guest = env.Notifier.MatchStarted.Single(m => m.Connection == "c2").Dto;
        Assert.Equal(host.MatchId, guest.MatchId);
        Assert.Equal(host.Seed, guest.Seed);                 // у обоих одинаковые фигуры
        Assert.Equal(host.Settings, guest.Settings);
        Assert.Equal("Bob", host.Opponent);
        Assert.Equal("Alice", guest.Opponent);
        Assert.True(started.Seed != 0);
        Assert.True(env.Audit.Has("Bob", "lobby_joined", true));
        Assert.True(env.Audit.Has("Alice", "match_started", true));
    }

    [Fact]
    public async Task CannotJoinOwnLobby_UnknownLobby_OrWhileBusy()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        env.Login("c2", "Bob");
        env.Login("c3", "Carol");
        await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel);
        await env.Service.CreateLobbyAsync("c2", GameSettings.DefaultDuel);
        var aliceLobby = env.Service.GetLobbies().Single(l => l.HostName == "Alice").Id;

        Assert.Equal(ErrorCodes.OwnLobby, (await env.Service.JoinLobbyAsync("c1", aliceLobby)).Error);
        Assert.Equal(ErrorCodes.LobbyNotFound, (await env.Service.JoinLobbyAsync("c3", Guid.NewGuid())).Error);
        Assert.Equal(ErrorCodes.InvalidState, (await env.Service.JoinLobbyAsync("c2", aliceLobby)).Error);   // Боб сам ждёт в лобби
    }

    [Fact]
    public async Task OnlyOnePlayerWinsTheRaceForALobby()
    {
        var env = new Env();
        env.Login("host", "Host");
        for (int i = 0; i < 20; i++) env.Login("g" + i, "Guest" + i);
        await env.Service.CreateLobbyAsync("host", GameSettings.DefaultDuel);
        var lobbyId = env.Service.GetLobbies().Single().Id;

        var results = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(i => Task.Run(() => env.Service.JoinLobbyAsync("g" + i, lobbyId))));

        Assert.Equal(1, results.Count(r => r.Ok));
        Assert.Equal(19, results.Count(r => r.Error == ErrorCodes.LobbyNotFound));
        Assert.Equal(2, env.Notifier.MatchStarted.Count);    // матч начался ровно один
    }

    [Fact]
    public async Task HostDisconnecting_RemovesTheLobby()
    {
        var env = new Env();
        env.Login("c1", "Alice");
        await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel);
        var id = env.Service.GetLobbies().Single().Id;

        await env.Service.DisconnectedAsync("c1");

        Assert.Equal(0, env.Service.GetLobbies().Count);
        Assert.Equal(id, env.Notifier.LobbiesRemoved.Single());
    }

    // ------------------------------------------------------------------ матч

    [Fact]
    public async Task InputsAreRelayedToTheOpponent_AndOnlyParticipantsMaySend()
    {
        var env = new Env();
        var match = await env.StartMatch();
        env.Login("c3", "Mallory");

        var inputs = new[] { new InputDto(2, (int)PlayerAction.MoveLeft) };
        Assert.True((await env.Service.SendInputsAsync("c1", match.MatchId, 5, inputs)).Ok);

        var relayed = env.Notifier.OpponentInputs.Single();
        Assert.Equal("c2", relayed.Connection);
        Assert.Equal(5, relayed.Dto.UpToTick);
        Assert.Equal(1, relayed.Dto.Inputs.Length);

        Assert.Equal(ErrorCodes.MatchNotFound, (await env.Service.SendInputsAsync("c3", match.MatchId, 5, inputs)).Error);
    }

    [Fact]
    public async Task OutscoringTheOpponent_EndsTheMatch_StatsAndNotificationsFollow()
    {
        var env = new Env();
        var match = await env.StartMatch();
        var toppedOut = Player.PlayUntilGameOver(match.Seed, match.Settings);
        var better = Player.Spread(match.Seed, match.Settings, untilScoreAbove: toppedOut.Score);

        Assert.True((await env.Service.SendInputsAsync("c1", match.MatchId, toppedOut.UpToTick, toppedOut.Inputs)).Ok);
        Assert.Equal(0, env.Notifier.MatchEnded.Count);          // у Боба очков пока не больше

        Assert.True((await env.Service.SendInputsAsync("c2", match.MatchId, better.UpToTick, better.Inputs)).Ok);

        Assert.Equal(2, env.Notifier.MatchEnded.Count);
        Assert.True(env.Notifier.MatchEnded.All(e => e.Dto.Winner == "Bob" && e.Dto.Reason == EndReasons.GameOver));
        var players = env.Notifier.MatchEnded[0].Dto.Players;
        Assert.Equal(toppedOut.Score, players.Single(p => p.Nick == "Alice").Score);
        Assert.Equal(better.Score, players.Single(p => p.Nick == "Bob").Score);
        Assert.Equal("Bob", env.Stats.Matches.Single().Winner);
        Assert.True(env.Audit.Has("Bob", "match_finished", true));

        // Оба снова свободны и могут создать новое лобби.
        Assert.True((await env.Service.CreateLobbyAsync("c1", GameSettings.DefaultDuel)).Ok);
    }

    [Fact]
    public async Task Surrender_GivesTheWinToTheOpponent()
    {
        var env = new Env();
        var match = await env.StartMatch();

        Assert.True((await env.Service.LeaveMatchAsync("c2", match.MatchId)).Ok);

        Assert.True(env.Notifier.MatchEnded.All(e => e.Dto.Winner == "Alice" && e.Dto.Reason == EndReasons.Surrender));
        Assert.Equal("Alice", env.Stats.Matches.Single().Winner);
    }

    [Fact]
    public async Task Disconnect_DuringAMatch_IsALoss()
    {
        var env = new Env();
        var match = await env.StartMatch();

        await env.Service.DisconnectedAsync("c2");

        var ended = env.Notifier.MatchEnded.Single();                 // сообщение получает только оставшийся
        Assert.Equal("c1", ended.Connection);
        Assert.Equal("Alice", ended.Dto.Winner);
        Assert.Equal(EndReasons.Disconnected, ended.Dto.Reason);
        Assert.Equal(match.MatchId, ended.Dto.MatchId);
    }

    [Fact]
    public async Task SilentPlayers_AreHandledByTheWatchdogTick()
    {
        var env = new Env();
        await env.StartMatch();
        var match = env.Notifier.MatchStarted.First().Dto;

        env.Time.Advance(TimeSpan.FromSeconds(2));
        Assert.True((await env.Service.SendInputsAsync("c1", match.MatchId, 10, Array.Empty<InputDto>())).Ok);
        env.Time.Advance(TimeSpan.FromSeconds(4));               // Боб молчит уже 6 секунд, Алиса — 4
        await env.Service.TickAsync();

        Assert.Equal(2, env.Notifier.MatchEnded.Count);
        Assert.True(env.Notifier.MatchEnded.All(e => e.Dto.Winner == "Alice" && e.Dto.Reason == EndReasons.Timeout));
    }

    [Fact]
    public async Task CheatingPlayer_IsDisqualified()
    {
        var env = new Env();
        env.Options.MaxViolations = 3;
        var match = await env.StartMatch();

        for (int i = 0; i < 3; i++)
            Assert.False((await env.Service.SendInputsAsync("c1", match.MatchId, -5, Array.Empty<InputDto>())).Ok);

        Assert.True(env.Notifier.MatchEnded.All(e => e.Dto.Winner == "Bob" && e.Dto.Reason == EndReasons.ProtocolViolation));
        Assert.True(env.Audit.Has("Alice", "input_rejected", false));
    }

    [Fact]
    public async Task LogInjection_IsNeutralized()
    {
        var env = new Env();
        env.Service.Login("c1", "evil\nname\u0001" + new string('x', 100));
        var entry = env.Audit.Entries.Single();
        Assert.True(!entry.User.Any(char.IsControl));
        Assert.True(entry.User.Length <= 40);
    }
}
