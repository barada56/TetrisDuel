using Tetris.Contracts;
using Tetris.Core;

namespace Tetris.Duel;

/// <summary>Пакет вводов для отправки на сервер: «до тика UpToTick (не включая) я нажимал вот это».</summary>
public sealed record OutgoingBatch(int UpToTick, InputDto[] Inputs);

/// <summary>
/// Клиентская логика одного матча без привязки к окнам и сети.
/// Своя доска симулируется локально (управление без задержки), вводы уходят на сервер пакетами.
/// Доска соперника показывается «зеркалом»: клиент получает его вводы и проигрывает ту же игру
/// (тот же seed и настройки), поэтому поле, счёт и фигуры по сети не передаются.
/// </summary>
public sealed class DuelSession
{
    /// <summary>Как часто отправлять пакеты (в тиках): 4 тика ≈ 67 мс.</summary>
    public const int SendIntervalTicks = 4;

    // Сервер не принимает пакеты длиннее 300 тиков; больше этого от него не ждём.
    private const int MaxOpponentJump = 600;

    private int _sentInputs;
    private int _sentUpTo;

    public DuelSession(Guid matchId, ulong seed, GameSettings settings, string opponentName)
    {
        MatchId = matchId;
        OpponentName = opponentName;
        Own = new GameState(seed, settings);
        Opponent = new BatchSimulator(seed, settings);
    }

    public Guid MatchId { get; }

    public string OpponentName { get; }

    /// <summary>Моя игра (локальная симуляция).</summary>
    public GameState Own { get; }

    /// <summary>Зеркало игры соперника.</summary>
    public BatchSimulator Opponent { get; }

    /// <summary>Один тик моей игры. После конца партии (поле заполнено или время вышло) тики не выполняются.</summary>
    public void Tick(IReadOnlyList<PlayerAction> actions)
    {
        if (!Own.IsFinished)
            Own.Tick(actions);
    }

    /// <summary>Пора ли отправлять пакет: накопилось несколько тиков либо партия закончилась и конец ещё не отправлен.</summary>
    public bool IsBatchDue => Own.TickCount - _sentUpTo >= SendIntervalTicks
                              || (Own.IsFinished && Own.TickCount > _sentUpTo);

    /// <summary>Забирает всё, что ещё не отправлено. Возвращает null, если новых тиков нет.</summary>
    public OutgoingBatch? TakeBatch()
    {
        if (Own.TickCount <= _sentUpTo) return null;

        var inputs = new List<InputDto>();
        for (int i = _sentInputs; i < Own.Inputs.Count; i++)
            inputs.Add(new InputDto(Own.Inputs[i].Tick, (int)Own.Inputs[i].Action));

        _sentInputs = Own.Inputs.Count;
        _sentUpTo = Own.TickCount;
        return new OutgoingBatch(_sentUpTo, inputs.ToArray());
    }

    /// <summary>Применяет пакет вводов соперника. Некорректные и устаревшие пакеты игнорируются.</summary>
    /// <returns>true, если зеркало продвинулось.</returns>
    public bool ApplyOpponent(OpponentInputsDto dto)
    {
        if (dto.MatchId != MatchId || dto.Inputs == null) return false;
        if (dto.UpToTick <= Opponent.Progress) return false;
        if (dto.UpToTick - Opponent.Progress > MaxOpponentJump) return false;

        var events = new List<InputEvent>(dto.Inputs.Length);
        foreach (var input in dto.Inputs)
        {
            if (input.Tick < Opponent.Progress || input.Tick >= dto.UpToTick) continue;
            if (!Enum.IsDefined(typeof(PlayerAction), input.Action) || input.Action == (int)PlayerAction.None) continue;
            events.Add(new InputEvent(input.Tick, (PlayerAction)input.Action));
        }

        Opponent.Advance(dto.UpToTick, events);
        return true;
    }
}
