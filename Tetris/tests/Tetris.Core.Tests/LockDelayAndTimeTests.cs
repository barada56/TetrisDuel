using Tetris.Core;
using Xunit;

namespace Tetris.Core.Tests;

public class LockDelayAndTimeTests
{
    /// <summary>Опускает фигуру мягким сбросом до опоры. Возвращает игру, где фигура только что приземлилась.</summary>
    private static GameState Landed()
    {
        var gs = new GameState(1);
        int guard = 0;
        while (!gs.IsOnGround && guard++ < 100)
            gs.Tick(PlayerAction.SoftDrop);

        Assert.True(gs.IsOnGround);
        Assert.Equal(0, gs.PiecesLocked);          // приземлилась, но ещё не зафиксирована
        return gs;
    }

    // ------------------------------------------------------------------ задержка приземления

    [Fact]
    public void LandedPiece_LocksOnlyAfterTheDelay()
    {
        var gs = Landed();                          // приземляющий тик уже считается: таймер = 1

        for (int i = 0; i < GameState.LockDelayTicks - 2; i++) gs.Tick();
        Assert.Equal(0, gs.PiecesLocked);           // ещё можно успеть подвинуть

        gs.Tick();                                  // 30-й тик на опоре
        Assert.Equal(1, gs.PiecesLocked);
    }

    [Fact]
    public void HardDrop_StillLocksInstantly()
    {
        var gs = new GameState(1);
        gs.Tick(PlayerAction.HardDrop);
        Assert.Equal(1, gs.PiecesLocked);
    }

    [Fact]
    public void SoftDrop_OnTheGround_DoesNotLockByItself()
    {
        var gs = Landed();
        for (int i = 0; i < 5; i++) gs.Tick(PlayerAction.SoftDrop);
        Assert.Equal(0, gs.PiecesLocked);
    }

    [Fact]
    public void SlidingOnTheGround_ExtendsTheDelay_ButOnlyALimitedNumberOfTimes()
    {
        var gs = Landed();

        // 15 раз: подождали почти до фиксации и подвинули — таймер сбросился.
        for (int r = 0; r < GameState.MaxLockResets; r++)
        {
            for (int i = 0; i < 20; i++) gs.Tick();
            gs.Tick(r % 2 == 0 ? PlayerAction.MoveLeft : PlayerAction.MoveRight);
            Assert.Equal(0, gs.PiecesLocked);
        }

        // Сбросы кончились: очередной сдвиг таймер уже не обнуляет.
        gs.Tick(PlayerAction.MoveRight);
        for (int i = 0; i < 27; i++) gs.Tick();
        Assert.Equal(0, gs.PiecesLocked);

        gs.Tick();
        Assert.Equal(1, gs.PiecesLocked);           // зафиксировалась, сколько ни двигай
    }

    [Fact]
    public void RotatingOnTheGround_AlsoResetsTheTimer()
    {
        var gs = Landed();
        for (int i = 0; i < 25; i++) gs.Tick();
        gs.Tick(PlayerAction.RotateCW);             // поворот на опоре (если он удался) продлевает задержку
        for (int i = 0; i < 20; i++) gs.Tick();
        Assert.Equal(0, gs.PiecesLocked);
    }

    [Fact]
    public void NewPiece_StartsWithAFreshTimer()
    {
        var gs = Landed();
        gs.Tick(PlayerAction.HardDrop);             // следующая фигура появляется с нуля
        Assert.Equal(1, gs.PiecesLocked);
        Assert.False(gs.IsOnGround);

        for (int i = 0; i < GameState.LockDelayTicks + 5; i++) gs.Tick();   // в воздухе таймер не идёт
        Assert.Equal(1, gs.PiecesLocked);
    }

    // ------------------------------------------------------------------ лимит времени

    [Fact]
    public void TimeLimit_EndsTheGame_AndNoMoreTicksAreCounted()
    {
        var gs = new GameState(1, new GameSettings(10, 1, TimeLimitSeconds: 60));
        Assert.Equal(3600, gs.TimeLimitTicks);

        for (int i = 0; i < 3599; i++) gs.Tick();
        Assert.False(gs.IsTimeUp);

        gs.Tick();
        Assert.True(gs.IsTimeUp);
        Assert.True(gs.IsFinished);
        Assert.False(gs.IsGameOver);                // время вышло, но поле не заполнено
        Assert.Equal(3600, gs.TickCount);

        long score = gs.Score;
        gs.Tick(PlayerAction.HardDrop);             // после конца времени ничего не меняется
        Assert.Equal(3600, gs.TickCount);
        Assert.Equal(score, gs.Score);
    }

    [Fact]
    public void WithoutTimeLimit_TheGameNeverTimesOut()
    {
        var gs = new GameState(1);
        for (int i = 0; i < 5000 && !gs.IsGameOver; i++) gs.Tick();
        Assert.False(gs.IsTimeUp);
    }

    [Fact]
    public void BatchSimulator_StopsAtTheTimeLimit()
    {
        var sim = new BatchSimulator(1, new GameSettings(10, 1, 60));
        sim.Advance(100_000, Array.Empty<InputEvent>());

        Assert.Equal(3600, sim.Progress);
        Assert.True(sim.IsFinished);
        Assert.False(sim.IsGameOver);
    }

    [Fact]
    public void TimeLimitSettings_AreValidated()
    {
        foreach (int seconds in new[] { 60, 120, 180, 300 })
            Assert.True(new GameSettings(10, 1, seconds).TryValidateForDuel(out _));

        Assert.True(new GameSettings(10, 1, 0).TryValidate(out _));                // одиночная игра
        Assert.False(new GameSettings(10, 1, 0).TryValidateForDuel(out string e1));  // дуэль без лимита недопустима
        Assert.Equal("invalid_time_limit", e1);
        Assert.False(new GameSettings(10, 1, 90).TryValidate(out string e2));
        Assert.Equal("invalid_time_limit", e2);
        Assert.False(new GameSettings(10, 1, -60).TryValidate(out _));
        Assert.True(GameSettings.DefaultDuel.TryValidateForDuel(out _));
    }
}
