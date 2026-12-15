using Tetris.Contracts;
using Tetris.Core;
using Tetris.Server.Players;

namespace Tetris.Server.Matches;

/// <summary>Итог матча. Winner = null — ничья. Players — итоговые очки и линии обоих игроков.</summary>
public sealed record MatchOutcome(string? Winner, string Reason, PlayerResult[] Players);

/// <summary>Результат приёма пакета вводов.</summary>
/// <param name="Ok">Пакет принят.</param>
/// <param name="Error">Код ошибки, если пакет отклонён.</param>
/// <param name="Relay">Нужно ли пересылать пакет сопернику (не нужно для запоздалых пакетов уже проигравшего).</param>
public sealed record SubmitResult(bool Ok, string? Error = null, bool Relay = true);

/// <summary>
/// Один матч 1 на 1. Сервер сам повторяет партию каждого игрока по присланным вводам (BatchSimulator),
/// поэтому клиенту нельзя «объявить» победу. Побеждает тот, у кого больше очков, когда обе партии закончились
/// (поле заполнено или время вышло); если один уже закончил, а у другого очков больше, матч заканчивается сразу.
/// Класс не потокобезопасен и не знает о сети; им пользуется только GameService под блокировкой.
/// </summary>
public sealed class MatchSession
{
    private sealed class Slot
    {
        public Slot(PlayerSession player, BatchSimulator simulator, DateTimeOffset now)
        {
            Player = player;
            Simulator = simulator;
            LastActivityUtc = now;
        }

        public PlayerSession Player { get; }
        public BatchSimulator Simulator { get; }
        public DateTimeOffset LastActivityUtc { get; set; }
        public int Violations { get; set; }
    }

    private readonly MatchOptions _options;
    private readonly Slot[] _slots;

    public MatchSession(Guid id, PlayerSession first, PlayerSession second, ulong seed,
        GameSettings settings, DateTimeOffset createdUtc, MatchOptions options)
    {
        Id = id;
        Seed = seed;
        Settings = settings;
        _options = options;
        StartUtc = createdUtc.AddMilliseconds(options.CountdownMs);
        _slots = new[]
        {
            new Slot(first, new BatchSimulator(seed, settings), StartUtc),
            new Slot(second, new BatchSimulator(seed, settings), StartUtc),
        };
    }

    public Guid Id { get; }

    public ulong Seed { get; }

    public GameSettings Settings { get; }

    /// <summary>Момент, когда на серверных часах начинается тик 0.</summary>
    public DateTimeOffset StartUtc { get; }

    public MatchOutcome? Outcome { get; private set; }

    public bool IsFinished => Outcome != null;

    public PlayerSession First => _slots[0].Player;

    public PlayerSession Second => _slots[1].Player;

    public bool Contains(PlayerSession player) => FindSlot(player) != null;

    public PlayerSession? OpponentOf(PlayerSession player)
    {
        var slot = FindSlot(player);
        return slot == null ? null : (slot == _slots[0] ? _slots[1] : _slots[0]).Player;
    }

    /// <summary>Сколько тиков игрока уже проверено сервером.</summary>
    public int ProgressOf(PlayerSession player) => FindSlot(player)?.Simulator.Progress ?? 0;

    // ------------------------------------------------------------------ приём вводов

    /// <summary>
    /// Проверяет пакет целиком и, только если он корректен, применяет его.
    /// Пакет: «все нажатия игрока до тика <paramref name="upToTick"/> (не включая его)».
    /// </summary>
    public SubmitResult SubmitInputs(PlayerSession player, int upToTick, IReadOnlyList<InputDto>? inputs, DateTimeOffset now)
    {
        var slot = FindSlot(player);
        if (slot == null) return new SubmitResult(false, ErrorCodes.MatchNotFound);
        if (IsFinished) return new SubmitResult(false, ErrorCodes.MatchFinished);

        // Партия этого игрока уже закончилась: запоздалые пакеты молча игнорируем (это не нарушение).
        if (slot.Simulator.IsFinished) return new SubmitResult(true, Relay: false);

        string? error = Validate(slot, upToTick, inputs, now);
        if (error != null)
        {
            slot.Violations++;
            if (slot.Violations >= _options.MaxViolations)
                Finish(Opponent(slot).Player.Nick, EndReasons.ProtocolViolation);
            return new SubmitResult(false, error);
        }

        slot.LastActivityUtc = now;
        slot.Simulator.Advance(upToTick, inputs!.Select(i => new InputEvent(i.Tick, (PlayerAction)i.Action)).ToList());
        Evaluate();
        return new SubmitResult(true);
    }

    private string? Validate(Slot slot, int upToTick, IReadOnlyList<InputDto>? inputs, DateTimeOffset now)
    {
        if (inputs == null) return ErrorCodes.InvalidBatch;

        int progress = slot.Simulator.Progress;
        if (upToTick <= progress) return ErrorCodes.TickNotIncreasing;
        if (upToTick - progress > _options.MaxBatchTicks) return ErrorCodes.BatchTooLarge;

        // Партия не может длиться дольше лимита времени матча.
        int limit = Settings.TimeLimitSeconds * MatchOptions.TicksPerSecond;
        if (limit > 0 && upToTick > limit) return ErrorCodes.InvalidBatch;

        // Нельзя «прожить» больше тиков, чем прошло времени (с запасом на сеть).
        long serverTick = (long)Math.Floor((now - StartUtc).TotalSeconds * MatchOptions.TicksPerSecond);
        if (upToTick > serverTick + _options.AheadToleranceTicks) return ErrorCodes.TickTooFarAhead;

        if (inputs.Count > _options.MaxInputsPerBatch) return ErrorCodes.TooManyInputs;

        int previousTick = progress;
        int perTick = 0;
        foreach (var input in inputs)
        {
            // Вводы упорядочены по тику и лежат в диапазоне [progress, upToTick).
            if (input.Tick < previousTick || input.Tick >= upToTick) return ErrorCodes.InvalidInput;
            if (!Enum.IsDefined(typeof(PlayerAction), input.Action) || input.Action == (int)PlayerAction.None)
                return ErrorCodes.InvalidInput;

            perTick = input.Tick == previousTick && perTick > 0 ? perTick + 1 : 1;
            if (perTick > _options.MaxInputsPerTick) return ErrorCodes.TooManyInputs;
            previousTick = input.Tick;
        }

        return null;
    }

    // ------------------------------------------------------------------ завершение

    /// <summary>Игрок вышел, отключился или сдался.</summary>
    public void Forfeit(PlayerSession player, string reason)
    {
        if (IsFinished) return;
        var slot = FindSlot(player);
        if (slot == null) return;
        Finish(Opponent(slot).Player.Nick, reason);
    }

    /// <summary>Проверка таймаутов: молчащему игроку засчитывается поражение.</summary>
    public void CheckTimeouts(DateTimeOffset now)
    {
        if (IsFinished) return;

        var limit = TimeSpan.FromSeconds(_options.SilenceTimeoutSeconds);
        bool firstSilent = !_slots[0].Simulator.IsFinished && now - _slots[0].LastActivityUtc > limit;
        bool secondSilent = !_slots[1].Simulator.IsFinished && now - _slots[1].LastActivityUtc > limit;

        if (firstSilent && secondSilent) Finish(null, EndReasons.Timeout);
        else if (firstSilent) Finish(_slots[1].Player.Nick, EndReasons.Timeout);
        else if (secondSilent) Finish(_slots[0].Player.Nick, EndReasons.Timeout);
    }

    /// <summary>
    /// Кто победил? Очки только растут, поэтому результат можно объявить, как только он стал необратим:
    /// <list type="bullet">
    /// <item>обе партии закончились (поле заполнено или время вышло) — побеждает тот, у кого больше очков
    /// (при равенстве — больше линий, иначе ничья);</item>
    /// <item>одна партия закончилась, а у соперника, который ещё играет, очков уже больше — он побеждает сразу:
    /// у закончившего очки больше не вырастут, а у играющего не убавятся.</item>
    /// </list>
    /// Так скорость вознаграждается: быстро набрать очки и потом проиграть выгоднее, чем долго и осторожно играть вхолостую.
    /// </summary>
    private void Evaluate()
    {
        var a = _slots[0];
        var b = _slots[1];
        bool aDone = a.Simulator.IsFinished;
        bool bDone = b.Simulator.IsFinished;
        long scoreA = a.Simulator.State.Score;
        long scoreB = b.Simulator.State.Score;

        if (aDone && bDone)
        {
            bool timeUp = a.Simulator.State.IsTimeUp || b.Simulator.State.IsTimeUp;
            Finish(WinnerByScore(a, b), timeUp ? EndReasons.TimeUp : EndReasons.GameOver);
        }
        else if (aDone && scoreB > scoreA)
        {
            Finish(b.Player.Nick, ReasonOf(a));
        }
        else if (bDone && scoreA > scoreB)
        {
            Finish(a.Player.Nick, ReasonOf(b));
        }
    }

    private static string ReasonOf(Slot finished)
        => finished.Simulator.IsGameOver ? EndReasons.GameOver : EndReasons.TimeUp;

    private static string? WinnerByScore(Slot a, Slot b)
    {
        var stateA = a.Simulator.State;
        var stateB = b.Simulator.State;

        if (stateA.Score != stateB.Score)
            return stateA.Score > stateB.Score ? a.Player.Nick : b.Player.Nick;

        if (stateA.Lines != stateB.Lines)
            return stateA.Lines > stateB.Lines ? a.Player.Nick : b.Player.Nick;

        return null;   // всё поровну — ничья
    }

    private void Finish(string? winner, string reason)
    {
        if (IsFinished) return;

        var players = _slots
            .Select(s => new PlayerResult(s.Player.Nick, s.Simulator.State.Score, s.Simulator.State.Lines))
            .ToArray();
        Outcome = new MatchOutcome(winner, reason, players);
    }

    private Slot? FindSlot(PlayerSession player)
        => _slots[0].Player == player ? _slots[0] : _slots[1].Player == player ? _slots[1] : null;

    private Slot Opponent(Slot slot) => slot == _slots[0] ? _slots[1] : _slots[0];
}
