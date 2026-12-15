using Tetris.Contracts;
using Tetris.Core;
using Tetris.Server.Matches;
using Tetris.Server.Players;
using Xunit;

namespace Tetris.Server.Tests;

public class MatchSessionTests
{
    private static readonly GameSettings Settings = new(10, 1, TimeLimitSeconds: 60);   // минута = 3600 тиков
    private const ulong Seed = 777;

    private sealed class Fixture
    {
        public DateTimeOffset Created = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public PlayerSession A = new("a", "Alice");
        public PlayerSession B = new("b", "Bob");
        public MatchOptions Options = new()
        {
            CountdownMs = 0,
            AheadToleranceTicks = 1_000_000,
            MaxBatchTicks = 1_000_000,
            MaxInputsPerBatch = 1_000_000,
        };
        public MatchSession Match;

        public Fixture(Action<MatchOptions>? tweak = null)
        {
            tweak?.Invoke(Options);
            Match = new MatchSession(Guid.NewGuid(), A, B, Seed, Settings, Created, Options);
        }

        public DateTimeOffset Now(double seconds) => Created.AddSeconds(seconds);
    }

    private static InputDto[] None => Array.Empty<InputDto>();

    [Fact]
    public void HeartbeatBatch_IsAccepted_AndAdvancesProgress()
    {
        var f = new Fixture();
        var result = f.Match.SubmitInputs(f.A, 10, None, f.Now(1));
        Assert.True(result.Ok);
        Assert.Equal(10, f.Match.ProgressOf(f.A));
        Assert.Equal(0, f.Match.ProgressOf(f.B));
    }

    // ------------------------------------------------------------------ кто победил

    [Fact]
    public void HigherScoreWins_EvenIfThatPlayerToppedOutFirst()
    {
        var f = new Fixture();
        var toppedOut = Player.PlayUntilGameOver(Seed, Settings);
        Assert.True(toppedOut.GameOver);
        Assert.True(toppedOut.Score > 0);

        Assert.True(f.Match.SubmitInputs(f.A, toppedOut.UpToTick, toppedOut.Inputs, f.Now(1)).Ok);
        Assert.False(f.Match.IsFinished);                       // у Боба очков пока не больше, а партия идёт

        // Боб весь матч ничего не делал: время вышло, очков у него нет.
        Assert.True(f.Match.SubmitInputs(f.B, 3600, None, f.Now(1)).Ok);

        Assert.True(f.Match.IsFinished);
        Assert.Equal("Alice", f.Match.Outcome!.Winner);          // Алиса проиграла первой, но набрала больше
    }

    [Fact]
    public void OutscoringAToppedOutPlayer_EndsTheMatchImmediately()
    {
        var f = new Fixture();
        var toppedOut = Player.PlayUntilGameOver(Seed, Settings);
        var better = Player.Spread(Seed, Settings, untilScoreAbove: toppedOut.Score);
        Assert.True(better.Score > toppedOut.Score);
        Assert.False(better.GameOver);                           // Боб ещё играет

        f.Match.SubmitInputs(f.A, toppedOut.UpToTick, toppedOut.Inputs, f.Now(1));
        Assert.False(f.Match.IsFinished);

        f.Match.SubmitInputs(f.B, better.UpToTick, better.Inputs, f.Now(1));

        Assert.True(f.Match.IsFinished);                         // догнать Боба уже нельзя
        Assert.Equal("Bob", f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.GameOver, f.Match.Outcome.Reason);
    }

    [Fact]
    public void BothToppedOut_TheHigherScoreWins()
    {
        var f = new Fixture();
        var high = Player.PlayUntilGameOver(Seed, Settings);
        // Те же фигуры, но каждую сперва двигают мягким сбросом: за клетку мягкого сброса дают 1 очко, а не 2.
        var low = Player.Play(Seed, Settings, (_, _) => new[] { PlayerAction.SoftDrop, PlayerAction.HardDrop });
        Assert.True(low.GameOver);
        Assert.True(low.Score < high.Score);

        f.Match.SubmitInputs(f.B, low.UpToTick, low.Inputs, f.Now(1));
        f.Match.SubmitInputs(f.A, high.UpToTick, high.Inputs, f.Now(1));

        Assert.Equal("Alice", f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.GameOver, f.Match.Outcome.Reason);
    }

    [Fact]
    public void EqualScores_AreADraw()
    {
        var f = new Fixture();
        var played = Player.PlayUntilGameOver(Seed, Settings);

        f.Match.SubmitInputs(f.A, played.UpToTick, played.Inputs, f.Now(1));
        f.Match.SubmitInputs(f.B, played.UpToTick, played.Inputs, f.Now(1));

        Assert.True(f.Match.IsFinished);
        Assert.Null(f.Match.Outcome!.Winner);
    }

    [Fact]
    public void TimeUp_BothAlive_HigherScoreWins()
    {
        var f = new Fixture();
        var scorer = Player.Play(Seed, Settings, (_, t) => t == 0 ? new[] { PlayerAction.HardDrop } : Array.Empty<PlayerAction>());
        var idle = Player.Idle(Seed, Settings, 3600);
        Assert.False(scorer.GameOver || idle.GameOver);          // партии закончились именно по времени
        Assert.Equal(3600, scorer.UpToTick);
        Assert.True(scorer.Score > 0);

        f.Match.SubmitInputs(f.B, idle.UpToTick, idle.Inputs, f.Now(1));
        Assert.False(f.Match.IsFinished);                        // Алиса ещё не отчиталась — вдруг у неё больше
        f.Match.SubmitInputs(f.A, scorer.UpToTick, scorer.Inputs, f.Now(1));

        Assert.Equal("Alice", f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.TimeUp, f.Match.Outcome.Reason);
    }

    [Fact]
    public void TimeUp_EqualScores_IsADraw()
    {
        var f = new Fixture();
        f.Match.SubmitInputs(f.A, 3600, None, f.Now(1));
        f.Match.SubmitInputs(f.B, 3600, None, f.Now(1));

        Assert.Null(f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.TimeUp, f.Match.Outcome.Reason);
    }

    [Fact]
    public void Outcome_ReportsFinalScoresOfBothPlayers()
    {
        var f = new Fixture();
        var toppedOut = Player.PlayUntilGameOver(Seed, Settings);
        var better = Player.Spread(Seed, Settings, untilScoreAbove: toppedOut.Score);

        f.Match.SubmitInputs(f.A, toppedOut.UpToTick, toppedOut.Inputs, f.Now(1));
        f.Match.SubmitInputs(f.B, better.UpToTick, better.Inputs, f.Now(1));

        var players = f.Match.Outcome!.Players;
        Assert.Equal(2, players.Length);
        Assert.Equal("Alice", players[0].Nick);
        Assert.Equal(toppedOut.Score, players[0].Score);
        Assert.Equal(better.Score, players[1].Score);
        Assert.True(players[1].Score > players[0].Score);
    }

    [Fact]
    public void SurvivingLongerAloneDoesNotWin()
    {
        // Раньше победителем считался тот, кто не проиграл первым. Теперь одно выживание ничего не даёт.
        var f = new Fixture();
        var fast = Player.PlayUntilGameOver(Seed, Settings);
        f.Match.SubmitInputs(f.A, fast.UpToTick, fast.Inputs, f.Now(1));
        f.Match.SubmitInputs(f.B, 3600, None, f.Now(1));         // Боб «выжил» всю минуту, ничего не делая

        Assert.NotEqual("Bob", f.Match.Outcome!.Winner);
    }

    [Fact]
    public void TickMustIncrease()
    {
        var f = new Fixture();
        f.Match.SubmitInputs(f.A, 10, None, f.Now(1));
        Assert.Equal(ErrorCodes.TickNotIncreasing, f.Match.SubmitInputs(f.A, 10, None, f.Now(1)).Error);
        Assert.Equal(ErrorCodes.TickNotIncreasing, f.Match.SubmitInputs(f.A, 5, None, f.Now(1)).Error);
    }

    [Fact]
    public void CannotLiveLongerThanTheClockAllows()
    {
        var f = new Fixture(o => o.AheadToleranceTicks = 60);
        // Через 1 секунду на сервере прошло 60 тиков; с допуском 60 можно заявить не больше 120.
        Assert.True(f.Match.SubmitInputs(f.A, 120, None, f.Now(1)).Ok);
        var result = f.Match.SubmitInputs(f.B, 121, None, f.Now(1));
        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.TickTooFarAhead, result.Error);
    }

    [Fact]
    public void OversizedBatches_AreRejected()
    {
        var f = new Fixture(o => { o.MaxBatchTicks = 100; o.MaxInputsPerBatch = 5; });
        Assert.Equal(ErrorCodes.BatchTooLarge, f.Match.SubmitInputs(f.A, 101, None, f.Now(1)).Error);

        var many = Enumerable.Range(0, 6).Select(t => new InputDto(t, (int)PlayerAction.MoveLeft)).ToArray();
        Assert.Equal(ErrorCodes.TooManyInputs, f.Match.SubmitInputs(f.A, 50, many, f.Now(1)).Error);
    }

    [Fact]
    public void TooManyInputsInOneTick_AreRejected()
    {
        var f = new Fixture();
        var burst = Enumerable.Range(0, 7).Select(_ => new InputDto(3, (int)PlayerAction.MoveLeft)).ToArray();
        Assert.Equal(ErrorCodes.TooManyInputs, f.Match.SubmitInputs(f.A, 10, burst, f.Now(1)).Error);

        var ok = Enumerable.Range(0, 6).Select(_ => new InputDto(3, (int)PlayerAction.MoveLeft)).ToArray();
        Assert.True(f.Match.SubmitInputs(f.A, 10, ok, f.Now(1)).Ok);
    }

    [Fact]
    public void InvalidInputs_AreRejected_AndNothingIsApplied()
    {
        var f = new Fixture();
        var cases = new[]
        {
            new[] { new InputDto(5, 99) },                                           // неизвестное действие
            new[] { new InputDto(5, (int)PlayerAction.None) },                       // «пустое» действие
            new[] { new InputDto(10, (int)PlayerAction.MoveLeft) },                  // тик не меньше UpToTick
            new[] { new InputDto(-1, (int)PlayerAction.MoveLeft) },                  // тик из прошлого
            new[] { new InputDto(6, (int)PlayerAction.MoveLeft), new InputDto(5, (int)PlayerAction.MoveRight) }, // не по порядку
        };

        foreach (var batch in cases)
        {
            var result = f.Match.SubmitInputs(f.A, 10, batch, f.Now(1));
            Assert.False(result.Ok);
            Assert.Equal(ErrorCodes.InvalidInput, result.Error);
            Assert.Equal(0, f.Match.ProgressOf(f.A));     // половинчатых применений не бывает
        }
    }

    [Fact]
    public void BatchBeyondTheTimeLimit_IsRejected()
    {
        var f = new Fixture();
        Assert.True(f.Match.SubmitInputs(f.A, 3600, None, f.Now(1)).Ok);
        Assert.Equal(ErrorCodes.InvalidBatch, f.Match.SubmitInputs(f.B, 3601, None, f.Now(1)).Error);
    }

    [Fact]
    public void NullBatch_IsRejected()
    {
        var f = new Fixture();
        Assert.Equal(ErrorCodes.InvalidBatch, f.Match.SubmitInputs(f.A, 10, null, f.Now(1)).Error);
    }

    [Fact]
    public void RepeatedViolations_DisqualifyThePlayer()
    {
        var f = new Fixture(o => o.MaxViolations = 3);
        for (int i = 0; i < 3; i++)
            f.Match.SubmitInputs(f.A, 0, None, f.Now(1));      // каждый раз tick_not_increasing

        Assert.True(f.Match.IsFinished);
        Assert.Equal("Bob", f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.ProtocolViolation, f.Match.Outcome.Reason);
    }

    [Fact]
    public void LateBatchAfterOwnFinish_IsIgnoredWithoutViolation()
    {
        var f = new Fixture(o => o.MaxViolations = 1);
        var lost = Player.PlayUntilGameOver(Seed, Settings);
        f.Match.SubmitInputs(f.A, lost.UpToTick, lost.Inputs, f.Now(1));

        var late = f.Match.SubmitInputs(f.A, lost.UpToTick + 10, None, f.Now(1));
        Assert.True(late.Ok);
        Assert.False(late.Relay);
        Assert.False(f.Match.IsFinished);                   // нарушением это не считается
    }

    [Fact]
    public void SilentPlayer_LosesByTimeout()
    {
        var f = new Fixture(o => o.SilenceTimeoutSeconds = 5);
        f.Match.SubmitInputs(f.B, 10, None, f.Now(4));

        f.Match.CheckTimeouts(f.Now(4.5));
        Assert.False(f.Match.IsFinished);

        f.Match.CheckTimeouts(f.Now(6));                   // Алиса молчит больше 5 секунд, Боб — нет
        Assert.True(f.Match.IsFinished);
        Assert.Equal("Bob", f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.Timeout, f.Match.Outcome.Reason);
    }

    [Fact]
    public void BothSilent_IsADraw()
    {
        var f = new Fixture();
        f.Match.CheckTimeouts(f.Now(60));
        Assert.True(f.Match.IsFinished);
        Assert.Null(f.Match.Outcome!.Winner);
    }

    [Fact]
    public void Forfeit_GivesTheWinToTheOpponent()
    {
        var f = new Fixture();
        f.Match.Forfeit(f.B, EndReasons.Surrender);
        Assert.Equal("Alice", f.Match.Outcome!.Winner);
        Assert.Equal(EndReasons.Surrender, f.Match.Outcome.Reason);

        f.Match.Forfeit(f.A, EndReasons.Disconnected);      // повторное завершение ничего не меняет
        Assert.Equal("Alice", f.Match.Outcome.Winner);
    }

    [Fact]
    public void StrangersCannotSubmit()
    {
        var f = new Fixture();
        var stranger = new PlayerSession("x", "Mallory");
        Assert.Equal(ErrorCodes.MatchNotFound, f.Match.SubmitInputs(stranger, 10, None, f.Now(1)).Error);
        Assert.False(f.Match.Contains(stranger));
    }

    [Fact]
    public void AfterTheMatchEnds_NothingIsAccepted()
    {
        var f = new Fixture();
        f.Match.Forfeit(f.A, EndReasons.Surrender);
        Assert.Equal(ErrorCodes.MatchFinished, f.Match.SubmitInputs(f.B, 10, None, f.Now(1)).Error);
    }
}
