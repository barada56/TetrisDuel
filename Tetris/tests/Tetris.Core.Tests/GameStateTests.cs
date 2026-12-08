using Tetris.Core;
using Xunit;

namespace Tetris.Core.Tests;

public class GameStateTests
{
    /// <summary>Ключевой тест всей архитектуры: один seed + одинаковые вводы = одинаковый результат.</summary>
    [Fact]
    public void SameSeedAndInputs_ProduceIdenticalGame()
    {
        const ulong seed = 123456789;
        var a = PlayScriptedGame(seed);
        var b = PlayScriptedGame(seed);

        Assert.Equal(a.Score, b.Score);
        Assert.Equal(a.Lines, b.Lines);
        Assert.Equal(a.PiecesLocked, b.PiecesLocked);
        Assert.Equal(a.IsGameOver, b.IsGameOver);
        for (int y = 0; y < GameState.Height; y++)
            for (int x = 0; x < GameState.Width; x++)
                Assert.Equal(a.Field[y, x], b.Field[y, x]); // Field internal, виден через InternalsVisibleTo
    }

    /// <summary>Разные seed почти наверняка дают разную партию.</summary>
    [Fact]
    public void DifferentSeeds_ProduceDifferentGames()
    {
        var a = PlayScriptedGame(1);
        var b = PlayScriptedGame(2);
        Assert.NotEqual(a.PiecesLocked * 1000 + a.Score, b.PiecesLocked * 1000 + b.Score);
    }

    /// <summary>Горизонтальная I дополняет почти заполненный низ до полной строки — строка очищается.</summary>
    [Fact]
    public void FilledLine_IsCleared()
    {
        var gs = new GameState(seed: 42);

        // Низ поля: заполняем всё, кроме места под горизонтальную I (x = 3..6).
        int bottom = GameState.Height - 1;
        for (int x = 0; x < GameState.Width; x++)
            if (x is < 3 or > 6)
                gs.Field[bottom, x] = (int)PieceKind.J;

        // Конструктор уже заспавнил фигуру из мешка — через hold она уходит в резерв,
        // а на доску из инжекта выходит I (спавнится горизонтальной на x = 3).
        gs.InjectNextPiece(PieceKind.I);
        gs.Tick(PlayerAction.Hold);
        gs.Tick(PlayerAction.HardDrop);

        Assert.Equal(1, gs.Lines);
        Assert.True(gs.Score >= 100);
        for (int x = 0; x < GameState.Width; x++)
            Assert.Equal(0, gs.Field[bottom, x]);
    }

    /// <summary>Если постоянно хард-дропить, стак вырастет и наступит top-out.</summary>
    [Fact]
    public void StackingPiecesEventuallyEndsInGameOver()
    {
        var gs = new GameState(seed: 7);
        for (int i = 0; i < 200 && !gs.IsGameOver; i++)
            gs.Tick(PlayerAction.HardDrop);
        Assert.True(gs.IsGameOver);
        Assert.True(gs.PiecesLocked > 10);
    }

    /// <summary>Hold меняет текущую фигуру и блокирует повторный hold подряд.</summary>
    [Fact]
    public void Hold_SwapsPieceAndLocksUntilNextLock()
    {
        var gs = new GameState(seed: 99);
        var first = gs.CurrentKind;

        gs.Tick(PlayerAction.Hold);
        Assert.Equal(first, gs.HeldPiece);
        Assert.NotEqual(first, gs.CurrentKind);

        var afterHold = gs.CurrentKind;
        gs.Tick(PlayerAction.Hold); // должен быть проигнорирован
        Assert.Equal(afterHold, gs.CurrentKind);
    }

    // Генерируем «псевдо-игрока»: детерминированную последовательность вводов
    // из номера тика (без System.Random, чтобы тест был прозрачным).
    private static GameState PlayScriptedGame(ulong seed)
    {
        var gs = new GameState(seed);
        for (int tick = 0; tick < 5000 && !gs.IsGameOver; tick++)
        {
            var action = (PlayerAction)((tick % 17) switch
            {
                0 => 1,   // MoveLeft
                3 => 2,   // MoveRight
                5 => 4,   // HardDrop
                7 => 5,   // RotateCW
                11 => 6,  // RotateCCW
                13 => 3,  // SoftDrop
                _ => 0,   // None
            });
            gs.Tick(action);
        }
        return gs;
    }
}
