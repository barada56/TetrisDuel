using Tetris.Core;
using Xunit;

namespace Tetris.Core.Tests;

public class InputRepeaterTests
{
    /// <summary>Прогоняет n тиков и возвращает, на каких по счёту тиках (с 1) появился повтор.</summary>
    private static List<int> TicksWithRepeat(InputRepeater repeater, int ticks, PlayerAction expected)
    {
        var result = new List<int>();
        var output = new List<PlayerAction>();
        for (int t = 1; t <= ticks; t++)
        {
            output.Clear();
            repeater.Update(output);
            foreach (var a in output)
                if (a == expected) result.Add(t);
        }
        return result;
    }

    [Fact]
    public void HeldLeft_WaitsForDas_ThenRepeatsEveryArrTicks()
    {
        var r = new InputRepeater();
        r.Press(PlayerAction.MoveLeft);

        var ticks = TicksWithRepeat(r, 20, PlayerAction.MoveLeft);
        Assert.Equal(new[] { 10, 12, 14, 16, 18, 20 }.Length, ticks.Count);
        Assert.Equal(10, ticks[0]);
        Assert.Equal(12, ticks[1]);
        Assert.Equal(20, ticks[5]);
    }

    [Fact]
    public void ReleasedBeforeDas_NeverRepeats()
    {
        var r = new InputRepeater();
        r.Press(PlayerAction.MoveRight);
        Assert.Equal(0, TicksWithRepeat(r, 9, PlayerAction.MoveRight).Count);
        r.Release(PlayerAction.MoveRight);
        Assert.Equal(0, TicksWithRepeat(r, 30, PlayerAction.MoveRight).Count);
    }

    [Fact]
    public void ReleaseStopsRepeating()
    {
        var r = new InputRepeater();
        r.Press(PlayerAction.MoveLeft);
        Assert.True(TicksWithRepeat(r, 15, PlayerAction.MoveLeft).Count > 0);
        r.Release(PlayerAction.MoveLeft);
        Assert.Equal(0, TicksWithRepeat(r, 30, PlayerAction.MoveLeft).Count);
    }

    [Fact]
    public void LastPressedDirectionWins_AndFirstResumesAfterRelease()
    {
        var r = new InputRepeater();
        r.Press(PlayerAction.MoveLeft);
        r.Press(PlayerAction.MoveRight);                 // активным становится «вправо»

        Assert.Equal(0, TicksWithRepeat(r, 9, PlayerAction.MoveLeft).Count);
        Assert.True(TicksWithRepeat(r, 12, PlayerAction.MoveRight).Count > 0);

        r.Release(PlayerAction.MoveRight);               // «влево» всё ещё зажата — продолжаем влево
        var left = TicksWithRepeat(r, 12, PlayerAction.MoveLeft);
        Assert.True(left.Count > 0);
        Assert.Equal(10, left[0]);                       // задержка DAS начинается заново
    }

    [Fact]
    public void SoftDrop_RepeatsEveryTwoTicks()
    {
        var r = new InputRepeater();
        r.Press(PlayerAction.SoftDrop);
        Assert.Equal(5, TicksWithRepeat(r, 10, PlayerAction.SoftDrop).Count);
        r.Release(PlayerAction.SoftDrop);
        Assert.Equal(0, TicksWithRepeat(r, 10, PlayerAction.SoftDrop).Count);
    }

    [Fact]
    public void OtherActions_AreIgnored_AndResetClearsEverything()
    {
        var r = new InputRepeater();
        r.Press(PlayerAction.HardDrop);
        r.Press(PlayerAction.Hold);
        var output = new List<PlayerAction>();
        for (int i = 0; i < 30; i++) r.Update(output);
        Assert.Equal(0, output.Count);

        r.Press(PlayerAction.MoveLeft);
        r.Press(PlayerAction.SoftDrop);
        r.Reset();
        for (int i = 0; i < 30; i++) r.Update(output);
        Assert.Equal(0, output.Count);
    }
}
