using Tetris.Core;
using Xunit;

namespace Tetris.Core.Tests;

public class RotationTests
{
    /// <summary>Игра, в которой текущей фигурой гарантированно будет kind (через подстановку и hold).</summary>
    private static GameState WithPiece(PieceKind kind)
    {
        var gs = new GameState(1);
        gs.InjectNextPiece(kind);
        gs.Tick(PlayerAction.Hold);
        Assert.Equal(kind, gs.CurrentKind);
        return gs;
    }

    private static IEnumerable<(int X, int Y)> Cells(GameState gs)
    {
        var (kind, rotation, x, y) = gs.CurrentView;
        var m = PieceDefinitions.Matrix(kind, rotation);
        int n = m.GetLength(0);
        for (int dy = 0; dy < n; dy++)
            for (int dx = 0; dx < n; dx++)
                if (m[dx, dy]) yield return (x + dx, y + dy);
    }

    [Fact]
    public void SpawnOrientation_IsStandardSrs()
    {
        var t = PieceDefinitions.Matrix(PieceKind.T, 0);       // .#. / ### / ...
        Assert.True(t[1, 0]);
        Assert.True(t[0, 1] && t[1, 1] && t[2, 1]);
        Assert.False(t[0, 0]);
        Assert.False(t[1, 2]);

        var j = PieceDefinitions.Matrix(PieceKind.J, 0);       // #.. / ### / ...
        Assert.True(j[0, 0]);
        var l = PieceDefinitions.Matrix(PieceKind.L, 0);       // ..# / ### / ...
        Assert.True(l[2, 0]);
    }

    [Fact]
    public void RotationState1_IsClockwiseFromSpawn()
    {
        // T «носиком вверх» после поворота по часовой смотрит вправо: .#. / .## / .#.
        var r = PieceDefinitions.Matrix(PieceKind.T, 1);
        Assert.True(r[1, 0] && r[1, 1] && r[1, 2]);
        Assert.True(r[2, 1]);
        Assert.False(r[0, 1]);
    }

    [Fact]
    public void RotateCW_ChangesStateTo1_AndCCWReturnsBack()
    {
        foreach (PieceKind kind in Enum.GetValues(typeof(PieceKind)))
        {
            var gs = WithPiece(kind);
            var start = gs.CurrentView;

            gs.Tick(PlayerAction.RotateCW);
            Assert.Equal(1, gs.CurrentView.Rotation);

            gs.Tick(PlayerAction.RotateCCW);
            Assert.Equal(start, gs.CurrentView);
        }
    }

    [Fact]
    public void FourClockwiseRotations_ReturnToStart()
    {
        foreach (PieceKind kind in Enum.GetValues(typeof(PieceKind)))
        {
            var gs = WithPiece(kind);
            var start = gs.CurrentView;
            for (int i = 0; i < 4; i++) gs.Tick(PlayerAction.RotateCW);
            Assert.Equal(start, gs.CurrentView);
        }
    }

    [Fact]
    public void NewPiece_IsVisibleRightAfterSpawn()
    {
        foreach (PieceKind kind in Enum.GetValues(typeof(PieceKind)))
        {
            var gs = WithPiece(kind);
            bool anyVisible = false;
            foreach (var (_, y) in Cells(gs))
                if (y >= GameState.HiddenRows) anyVisible = true;
            Assert.True(anyVisible);
        }
    }

    [Fact]
    public void WallKick_PushesVerticalIAwayFromRightWall()
    {
        var gs = WithPiece(PieceKind.I);
        gs.Tick(PlayerAction.RotateCW);                       // вертикальная I, столбец x = X + 2
        for (int i = 0; i < 6; i++) gs.Tick(PlayerAction.MoveRight);
        Assert.Equal(7, gs.CurrentView.X);                    // крайний правый столбец поля (x = 9)

        gs.Tick(PlayerAction.RotateCW);                       // состояние 2 без сдвига вылезло бы за стену
        Assert.Equal(2, gs.CurrentView.Rotation);
        Assert.Equal(6, gs.CurrentView.X);                    // SRS: кик (-1, 0)
    }

    [Fact]
    public void RandomMovesAndRotations_NeverPutPieceOutsideTheFieldOrIntoBlocks()
    {
        var rnd = new Random(7);
        var actions = new[]
        {
            PlayerAction.MoveLeft, PlayerAction.MoveRight, PlayerAction.RotateCW,
            PlayerAction.RotateCCW, PlayerAction.SoftDrop, PlayerAction.HardDrop, PlayerAction.Hold,
        };

        for (int game = 0; game < 30; game++)
        {
            var gs = new GameState((ulong)(game + 1));
            for (int t = 0; t < 1500 && !gs.IsGameOver; t++)
            {
                gs.Tick(actions[rnd.Next(actions.Length)]);
                if (gs.IsGameOver) break;
                foreach (var (x, y) in Cells(gs))
                {
                    Assert.True(x >= 0 && x < GameState.Width);
                    Assert.True(y >= 0 && y < GameState.Height);
                    Assert.Equal(0, gs.Field[y, x]);
                }
            }
        }
    }
}
