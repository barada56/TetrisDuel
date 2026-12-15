namespace Tetris.Core;

/// <summary>
/// Прогоняет игру пакетами вводов: «до тика N включены такие-то нажатия».
/// Используется в двух местах: сервер проверяет им партии игроков, а клиент им же
/// показывает доску соперника. Так обе стороны гарантированно считают одно и то же.
/// </summary>
public sealed class BatchSimulator
{
    public BatchSimulator(ulong seed, GameSettings settings)
    {
        State = new GameState(seed, settings);
    }

    public GameState State { get; }

    /// <summary>Сколько тиков уже просимулировано (следующий тик имеет этот номер).</summary>
    public int Progress { get; private set; }

    /// <summary>Номер тика, на котором игра закончилась, либо -1, пока игра идёт.</summary>
    public int GameOverTick { get; private set; } = -1;

    public bool IsGameOver => GameOverTick >= 0;

    /// <summary>Партия закончилась: поле заполнено или вышло время. Дальше тики не симулируются.</summary>
    public bool IsFinished => IsGameOver || State.IsTimeUp;

    /// <summary>
    /// Симулирует тики с <see cref="Progress"/> до <paramref name="upToTick"/> (не включая его).
    /// Вводы должны быть отсортированы по тику; вводы вне диапазона игнорируются.
    /// Если партия закончилась раньше (game over или время вышло), оставшиеся тики не симулируются.
    /// </summary>
    public void Advance(int upToTick, IReadOnlyList<InputEvent> inputs)
    {
        if (upToTick < Progress)
            throw new ArgumentOutOfRangeException(nameof(upToTick), "Тик не может идти назад.");

        var actions = new List<PlayerAction>();
        int index = 0;

        while (Progress < upToTick && !IsFinished)
        {
            actions.Clear();

            while (index < inputs.Count && inputs[index].Tick <= Progress)
            {
                if (inputs[index].Tick == Progress)
                    actions.Add(inputs[index].Action);
                index++;
            }

            State.Tick(actions);

            if (State.IsGameOver)
                GameOverTick = Progress;

            Progress++;
        }
    }
}
