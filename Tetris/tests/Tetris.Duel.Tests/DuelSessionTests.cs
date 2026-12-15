using Tetris.Contracts;
using Tetris.Core;
using Tetris.Duel;
using Xunit;

namespace Tetris.Duel.Tests;

public class DuelSessionTests
{
    private static readonly Guid Match = Guid.NewGuid();
    private static readonly GameSettings Settings = new(10, 1);

    private static DuelSession NewSession() => new(Match, 99, Settings, "Bob");

    /// <summary>Играет n тиков случайными вводами и по пути отправляет пакеты, как настоящий клиент.</summary>
    private static List<OutgoingBatch> PlayAndCollect(DuelSession session, int ticks, int randomSeed)
    {
        var rnd = new Random(randomSeed);
        var actions = new[] { PlayerAction.MoveLeft, PlayerAction.MoveRight, PlayerAction.RotateCW, PlayerAction.HardDrop, PlayerAction.SoftDrop, PlayerAction.Hold };
        var batches = new List<OutgoingBatch>();

        for (int t = 0; t < ticks && !session.Own.IsGameOver; t++)
        {
            if (rnd.Next(4) == 0) session.Tick(new[] { actions[rnd.Next(actions.Length)] });
            else session.Tick(Array.Empty<PlayerAction>());

            if (session.IsBatchDue) batches.Add(session.TakeBatch()!);
        }
        if (session.IsBatchDue) batches.Add(session.TakeBatch()!);
        return batches;
    }

    [Fact]
    public void Batches_AreSentEveryFewTicks_AndCoverEverythingExactlyOnce()
    {
        var session = NewSession();
        var batches = PlayAndCollect(session, 200, 1);

        Assert.True(batches.Count >= 200 / DuelSession.SendIntervalTicks - 1);

        int previousUpTo = 0;
        int totalInputs = 0;
        foreach (var batch in batches)
        {
            Assert.True(batch.UpToTick > previousUpTo);
            Assert.True(batch.Inputs.All(i => i.Tick >= previousUpTo && i.Tick < batch.UpToTick));
            previousUpTo = batch.UpToTick;
            totalInputs += batch.Inputs.Length;
        }
        Assert.Equal(session.Own.TickCount, previousUpTo);
        Assert.Equal(session.Own.Inputs.Count, totalInputs);
    }

    [Fact]
    public void NothingToSend_WhenNoNewTicks()
    {
        var session = NewSession();
        Assert.False(session.IsBatchDue);
        Assert.Null(session.TakeBatch());

        session.Tick(Array.Empty<PlayerAction>());
        Assert.False(session.IsBatchDue);                 // меньше интервала
        Assert.Equal(1, session.TakeBatch()!.UpToTick);   // но забрать можно
        Assert.Null(session.TakeBatch());
    }

    [Fact]
    public void GameOver_MakesTheFinalBatchDue_ThenTicksStop()
    {
        var session = NewSession();
        while (!session.Own.IsGameOver) session.Tick(new[] { PlayerAction.HardDrop });

        Assert.True(session.IsBatchDue);
        var last = session.TakeBatch()!;
        Assert.Equal(session.Own.TickCount, last.UpToTick);
        Assert.False(session.IsBatchDue);

        int ticks = session.Own.TickCount;
        session.Tick(new[] { PlayerAction.HardDrop });
        Assert.Equal(ticks, session.Own.TickCount);       // после конца игры тики не идут
    }

    [Fact]
    public void OpponentMirror_ReproducesTheOpponentsGame_BatchByBatch()
    {
        var alice = NewSession();
        var bobMirror = NewSession();                      // у Боба зеркало Алисы (тот же seed)
        var batches = PlayAndCollect(alice, 1500, 5);

        foreach (var batch in batches)
        {
            Assert.True(bobMirror.ApplyOpponent(new OpponentInputsDto(Match, batch.UpToTick, batch.Inputs)));

            // После каждого пакета зеркало находится ровно там, где была игра Алисы на том же тике.
            Assert.Equal(batch.UpToTick, bobMirror.Opponent.Progress);
        }

        Assert.Equal(alice.Own.Score, bobMirror.Opponent.State.Score);
        Assert.Equal(alice.Own.Lines, bobMirror.Opponent.State.Lines);
        Assert.Equal(alice.Own.PiecesLocked, bobMirror.Opponent.State.PiecesLocked);
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < GameState.Width; x++)
                Assert.Equal(alice.Own.GetCell(x, y), bobMirror.Opponent.State.GetCell(x, y));
    }

    [Fact]
    public void StaleDuplicateAndForeignBatches_AreIgnored()
    {
        var session = NewSession();
        var good = new OpponentInputsDto(Match, 10, Array.Empty<InputDto>());

        Assert.True(session.ApplyOpponent(good));
        Assert.False(session.ApplyOpponent(good));                                                    // дубликат
        Assert.False(session.ApplyOpponent(new OpponentInputsDto(Match, 5, Array.Empty<InputDto>()))); // устарел
        Assert.False(session.ApplyOpponent(new OpponentInputsDto(Guid.NewGuid(), 50, Array.Empty<InputDto>()))); // чужой матч
        Assert.Equal(10, session.Opponent.Progress);
    }

    [Fact]
    public void HostileBatches_CannotFreezeOrCrashTheClient()
    {
        var session = NewSession();

        Assert.False(session.ApplyOpponent(new OpponentInputsDto(Match, int.MaxValue, Array.Empty<InputDto>())));   // «прыжок» в бесконечность
        Assert.False(session.ApplyOpponent(new OpponentInputsDto(Match, 10, null!)));

        var junk = new[] { new InputDto(3, 99), new InputDto(4, 0), new InputDto(-5, 1), new InputDto(50, 1) };
        Assert.True(session.ApplyOpponent(new OpponentInputsDto(Match, 10, junk)));                                // мусорные вводы пропускаются
        Assert.Equal(10, session.Opponent.Progress);
    }

    [Fact]
    public void TimeUp_MakesTheFinalBatchDue_ThenTicksStop()
    {
        var session = new DuelSession(Match, 99, new GameSettings(10, 1, TimeLimitSeconds: 60), "Bob");

        int sent = 0;
        while (!session.Own.IsFinished)
        {
            session.Tick(Array.Empty<PlayerAction>());
            if (session.IsBatchDue) sent = session.TakeBatch()!.UpToTick;
        }

        Assert.True(session.Own.IsTimeUp);
        Assert.False(session.Own.IsGameOver);
        Assert.Equal(3600, session.Own.TickCount);
        Assert.Equal(3600, sent);                       // конец партии успел уйти на сервер

        session.Tick(new[] { PlayerAction.HardDrop });
        Assert.Equal(3600, session.Own.TickCount);      // после конца времени игра не идёт
    }
}
