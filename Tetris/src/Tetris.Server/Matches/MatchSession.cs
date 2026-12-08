using Tetris.Contracts;
using Tetris.Core;
using Tetris.Server.Players;

namespace Tetris.Server.Matches;

/// <summary>Итог матча. Winner = null — ничья.</summary>
public sealed record MatchOutcome(string? Winner, string Reason);

/// <summary>Результат приёма пакета вводов.</summary>
/// <param name="Ok">Пакет принят.</param>
/// <param name="Error">Код ошибки, если пакет отклонён.</param>
/// <param name="Relay">Нужно ли пересылать пакет сопернику (не нужно для запоздалых пакетов уже проигравшего).</param>
public sealed record SubmitResult(bool Ok, string? Error = null, bool Relay = true);

/// <summary>
/// Один матч 1 на 1. Сервер сам повторяет партию каждого игрока по присланным вводам (BatchSimulator),
/// поэтому клиенту нельзя «объявить» победу: проигравший — тот, у кого игра закончилась раньше по тикам.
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

        // Игра этого игрока уже закончилась: запоздалые пакеты молча игнорируем (это не нарушение).
        if (slot.Simulator.IsGameOver) return new SubmitResult(true, Relay: false);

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
        bool firstSilent = !_slots[0].Simulator.IsGameOver && now - _slots[0].LastActivityUtc > limit;
        bool secondSilent = !_slots[1].Simulator.IsGameOver && now - _slots[1].LastActivityUtc > limit;

        if (firstSilent && secondSilent) Finish(null, EndReasons.Timeout);
        else if (firstSilent) Finish(_slots[1].Player.Nick, EndReasons.Timeout);
        else if (secondSilent) Finish(_slots[0].Player.Nick, EndReasons.Timeout);
    }

    /// <summary>
    /// Кто проиграл первым? Игра игрока A закончилась на тике gA. Игрок B точно «пережил» тик gA,
    /// только когда сервер проверил его партию дальше этого тика; до тех пор решение откладывается.
    /// </summary>
    private void Evaluate()
    {
        var a = _slots[0].Simulator;
        var b = _slots[1].Simulator;

        if (a.IsGameOver && b.IsGameOver)
        {
            if (a.GameOverTick < b.GameOverTick) Finish(_slots[1].Player.Nick, EndReasons.GameOver);
            else if (b.GameOverTick < a.GameOverTick) Finish(_slots[0].Player.Nick, EndReasons.GameOver);
            else Finish(null, EndReasons.GameOver);   // проиграли на одном тике — ничья
        }
        else if (a.IsGameOver && b.Progress > a.GameOverTick)
        {
            Finish(_slots[1].Player.Nick, EndReasons.GameOver);
        }
        else if (b.IsGameOver && a.Progress > b.GameOverTick)
        {
            Finish(_slots[0].Player.Nick, EndReasons.GameOver);
        }
    }

    private void Finish(string? winner, string reason)
    {
        if (IsFinished) return;
        Outcome = new MatchOutcome(winner, reason);
    }

    private Slot? FindSlot(PlayerSession player)
        => _slots[0].Player == player ? _slots[0] : _slots[1].Player == player ? _slots[1] : null;

    private Slot Opponent(Slot slot) => slot == _slots[0] ? _slots[1] : _slots[0];
}
