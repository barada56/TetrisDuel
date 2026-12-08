using Tetris.Core;
using Xunit;

namespace Tetris.Core.Tests;

public class BatchSimulatorTests
{
    private static readonly PlayerAction[] Actions =
    {
        PlayerAction.MoveLeft, PlayerAction.MoveRight, PlayerAction.SoftDrop, PlayerAction.HardDrop,
        PlayerAction.RotateCW, PlayerAction.RotateCCW, PlayerAction.Hold,
    };

    /// <summary>Играет «живую» партию случайными вводами и возвращает её вместе с записью вводов.</summary>
    private static GameState PlayLive(ulong seed, GameSettings settings, int maxTicks)
    {
        var rnd = new Random((int)seed);
        var game = new GameState(seed, settings);
        for (int t = 0; t < maxTicks && !game.IsGameOver; t++)
        {
            if (rnd.Next(3) == 0) game.Tick(Actions[rnd.Next(Actions.Length)]);
            else game.Tick();
        }
        return game;
    }

    private static bool SameBoard(GameState a, GameState b)
    {
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < GameState.Width; x++)
                if (a.GetCell(x, y) != b.GetCell(x, y)) return false;
        return true;
    }

    [Fact]
    public void Simulator_ReproducesTheLiveGame()
    {
        var live = PlayLive(11, GameSettings.Default, 6000);
        var sim = new BatchSimulator(11, GameSettings.Default);
        sim.Advance(live.TickCount, live.Inputs);

        Assert.Equal(live.Score, sim.State.Score);
        Assert.Equal(live.Lines, sim.State.Lines);
        Assert.Equal(live.PiecesLocked, sim.State.PiecesLocked);
        Assert.Equal(live.IsGameOver, sim.IsGameOver);
        Assert.True(SameBoard(live, sim.State));
    }

    [Fact]
    public void SplittingIntoBatches_GivesTheSameResult()
    {
        var live = PlayLive(5, new GameSettings(5, 3), 5000);
        var whole = new BatchSimulator(5, new GameSettings(5, 3));
        whole.Advance(live.TickCount, live.Inputs);

        var chunked = new BatchSimulator(5, new GameSettings(5, 3));
        for (int upTo = 3; ; upTo += 3)
        {
            int end = Math.Min(upTo, live.TickCount);
            chunked.Advance(end, live.Inputs.Where(i => i.Tick < end).ToList());
            if (end == live.TickCount) break;
        }

        Assert.Equal(whole.State.Score, chunked.State.Score);
        Assert.Equal(whole.GameOverTick, chunked.GameOverTick);
        Assert.True(SameBoard(whole.State, chunked.State));
    }

    [Fact]
    public void GameOverTick_MatchesTheLiveGame()
    {
        // Играем до конца жёсткими сбросами.
        var live = new GameState(3);
        while (!live.IsGameOver) live.Tick(PlayerAction.HardDrop);

        var sim = new BatchSimulator(3, GameSettings.Default);
        sim.Advance(live.TickCount, live.Inputs);

        Assert.True(sim.IsGameOver);
        Assert.Equal(live.TickCount - 1, sim.GameOverTick);   // игра закончилась на последнем засчитанном тике
        Assert.Equal(live.TickCount, sim.Progress);
    }

    [Fact]
    public void AfterGameOver_NoMoreTicksAreSimulated()
    {
        var sim = new BatchSimulator(3, GameSettings.Default);
        var inputs = Enumerable.Range(0, 100).Select(t => new InputEvent(t, PlayerAction.HardDrop)).ToList();
        sim.Advance(1000, inputs);

        Assert.True(sim.IsGameOver);
        Assert.True(sim.Progress < 1000);
    }

    [Fact]
    public void GoingBackInTime_IsRejected()
    {
        var sim = new BatchSimulator(1, GameSettings.Default);
        sim.Advance(10, Array.Empty<InputEvent>());
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.Advance(5, Array.Empty<InputEvent>()));
    }

    [Fact]
    public void TickCount_IncludesTheTickWhereTheGameEnded()
    {
        var game = new GameState(3);
        int calls = 0;
        while (!game.IsGameOver) { game.Tick(PlayerAction.HardDrop); calls++; }
        Assert.Equal(calls, game.TickCount);
    }

    [Fact]
    public void Settings_ChangeLevelProgression()
    {
        var fast = new GameState(1, new GameSettings(LinesPerLevel: 5, StartLevel: 4));
        Assert.Equal(4, fast.Level);

        Assert.True(new GameSettings(5, 1).TryValidate(out _));
        Assert.False(new GameSettings(7, 1).TryValidate(out string e1));
        Assert.Equal("invalid_lines_per_level", e1);
        Assert.False(new GameSettings(10, 11).TryValidate(out string e2));
        Assert.Equal("invalid_start_level", e2);
        Assert.False(default(GameSettings).TryValidate(out _));
        Assert.Throws<ArgumentException>(() => new GameState(1, new GameSettings(7, 1)));
    }
}
