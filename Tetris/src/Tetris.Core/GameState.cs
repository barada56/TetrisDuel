namespace Tetris.Core;

/// <summary>
/// Авторитетное игровое состояние одной доски. Полностью детерминировано:
/// одинаковый seed + одинаковая последовательность вводов = одинаковый результат.
/// Никакого реального времени внутри нет — только счётчик тиков (60 тиков/сек).
/// </summary>
public sealed class GameState
{
    public const int Width = 10;
    public const int Height = 22;      // 20 видимых строк + 2 скрытые сверху
    public const int HiddenRows = 2;

    /// <summary>
    /// Строка, на которой появляется фигура. Верхний ряд фигуры оказывается в скрытой зоне,
    /// нижний — в первой видимой строке, поэтому фигура видна сразу после появления.
    /// </summary>
    public const int SpawnY = 1;

    /// <summary>Сырое поле: [y, x], y = 0 — верх (скрытая зона). 0 = пусто, иначе (int)PieceKind.</summary>
    public const int TicksPerSecond = 60;

    /// <summary>Сколько тиков фигура может стоять на опоре, прежде чем зафиксируется (0,5 с, как в Tetr.io).</summary>
    public const int LockDelayTicks = 30;

    /// <summary>Сколько раз сдвиг или поворот на опоре могут «продлить» задержку (затем фигура фиксируется в любом случае).</summary>
    public const int MaxLockResets = 15;

    internal readonly int[,] Field = new int[Height, Width];

    private readonly XorShift64 _rng;
    private readonly Queue<PieceKind> _bag = new();
    private readonly List<InputEvent> _inputs = new();

    private ActivePiece _current;
    private PieceKind? _held;
    private bool _holdLocked;      // нельзя холдить дважды подряд
    private PieceKind? _injected;  // тестовый перехват следующей фигуры
    private int _gravityCounter;
    private int _lockTimer;        // сколько тиков подряд фигура стоит на опоре
    private int _lockResets;       // сколько раз сдвиг/поворот сбросили таймер
    private int _lowestY = SpawnY; // самая низкая строка, до которой фигура уже опускалась

    public long Score { get; private set; }
    public int Lines { get; private set; }
    public int PiecesLocked { get; private set; }
    /// <summary>Настройки партии (ускорение и стартовый уровень).</summary>
    public GameSettings Settings { get; }

    public int Level => Settings.StartLevel + Lines / Settings.LinesPerLevel;
    public int TickCount { get; private set; }
    public bool IsGameOver { get; private set; }

    /// <summary>Длительность партии в тиках (0 — без ограничения).</summary>
    public int TimeLimitTicks => Settings.TimeLimitSeconds * TicksPerSecond;

    /// <summary>Время партии вышло. Очки больше не начисляются.</summary>
    public bool IsTimeUp => TimeLimitTicks > 0 && TickCount >= TimeLimitTicks;

    /// <summary>Партия закончилась: поле заполнено или вышло время.</summary>
    public bool IsFinished => IsGameOver || IsTimeUp;

    /// <summary>Фигура стоит на опоре (внизу поля или на другой фигуре) и скоро зафиксируется.</summary>
    public bool IsOnGround => IsGrounded();

    public PieceKind? HeldPiece => _held;
    /// <summary>Следующая фигура в очереди для предпросмотра.</summary>
    public PieceKind NextPiece
    {
        get
        {
            if (_injected is { } injected)
                return injected;

            if (_bag.Count == 0)
                RefillBag();

            return _bag.Peek();
        }
    }
    public PieceKind CurrentKind => _current.Kind;

    /// <summary>Записанные вводы — будущий Replay (seed + этот список).</summary>
    public IReadOnlyList<InputEvent> Inputs => _inputs;

    /// <summary>Сколько тиков ждёт фигура между падениями на 1 строку (зависит от уровня).</summary>
    private int FallIntervalTicks => Math.Max(6, 48 - (Level - 1) * 4); // 48 тиков = 0.8 с на 1-м уровне

    public GameState(ulong seed) : this(seed, GameSettings.Default)
    {
    }

    public GameState(ulong seed, GameSettings settings)
    {
        if (!settings.TryValidate(out string error))
            throw new ArgumentException($"Некорректные настройки партии: {error}", nameof(settings));

        Settings = settings;
        _rng = new XorShift64(seed);
        SpawnNextPiece();
    }

    // ------------------------------------------------------------------ тик

    /// <summary>Один тик симуляции: сначала применяем вводы, потом гравитация и задержка приземления.</summary>
    public void Tick(IReadOnlyList<PlayerAction> actions)
    {
        if (IsFinished) return;

        foreach (var action in actions)
        {
            if (action == PlayerAction.None) continue;
            Apply(action);
            _inputs.Add(new InputEvent(TickCount, action));
            if (IsGameOver)
            {
                // Тик засчитывается, даже если игра закончилась посреди него: так «число тиков»
                // у клиента, сервера и в реплее всегда совпадает.
                TickCount++;
                return;
            }
        }

        _gravityCounter++;
        if (_gravityCounter >= FallIntervalTicks)
        {
            _gravityCounter = 0;
            TryFallOneRow();
        }

        UpdateLockDelay();

        TickCount++;
    }

    /// <summary>Удобная перегрузка для клиента: Tick(PlayerAction.MoveLeft) вместо массива.</summary>
    public void Tick(params PlayerAction[] actions) => Tick((IReadOnlyList<PlayerAction>)actions);

    // ------------------------------------------------------------------ вводы

    private void Apply(PlayerAction action)
    {
        switch (action)
        {
            case PlayerAction.MoveLeft: TryMove(dx: -1, dy: 0); break;
            case PlayerAction.MoveRight: TryMove(dx: 1, dy: 0); break;
            case PlayerAction.SoftDrop:
                // Мягкий сброс двигает фигуру вниз, но не фиксирует: на опоре работает задержка приземления.
                if (TryFallOneRow()) Score += 1; // +1 за строку мягкого сброса
                break;
            case PlayerAction.HardDrop:
                {
                    var p = _current;
                    int dropped = 0;
                    while (true)
                    {
                        var below = p with { Y = p.Y + 1 };
                        if (Collides(below)) break;
                        p = below;
                        dropped++;
                    }
                    _current = p;
                    Score += dropped * 2; // +2 за строку жёсткого сброса
                    LockCurrentPiece();
                    break;
                }
            case PlayerAction.RotateCW: TryRotate(+1); break;
            case PlayerAction.RotateCCW: TryRotate(-1); break;
            case PlayerAction.Hold: DoHold(); break;
        }
    }

    private bool TryMove(int dx, int dy)
    {
        var moved = _current with { X = _current.X + dx, Y = _current.Y + dy };
        if (Collides(moved)) return false;
        Place(moved);
        return true;
    }

    private bool TryFallOneRow() => TryMove(dx: 0, dy: 1);

    private bool IsGrounded() => Collides(_current with { Y = _current.Y + 1 });

    /// <summary>
    /// Ставит фигуру на новое место и ведёт учёт задержки приземления (как в Tetr.io):
    /// если фигура опустилась ниже, чем когда-либо, счётчики обнуляются; если она сдвинулась или повернулась
    /// на опоре, таймер сбрасывается — но не больше <see cref="MaxLockResets"/> раз.
    /// </summary>
    private void Place(ActivePiece piece)
    {
        _current = piece;

        if (piece.Y > _lowestY)
        {
            _lowestY = piece.Y;
            _lockResets = 0;
            _lockTimer = 0;
        }
        else if (IsGrounded() && _lockResets < MaxLockResets)
        {
            _lockTimer = 0;
            _lockResets++;
        }
    }

    /// <summary>Пока фигура стоит на опоре, таймер растёт; по истечении <see cref="LockDelayTicks"/> она фиксируется.</summary>
    private void UpdateLockDelay()
    {
        if (!IsGrounded())
        {
            _lockTimer = 0;
            return;
        }

        if (++_lockTimer >= LockDelayTicks)
            LockCurrentPiece();
    }

    private void ResetLockState()
    {
        _lockTimer = 0;
        _lockResets = 0;
        _lowestY = _current.Y;
    }

    private void TryRotate(int direction)
    {
        int from = _current.Rotation;
        int newRotation = (from + direction + 4) % 4;

        // Полная SRS: перебираем 5 смещений из таблицы (для O — одно, нулевое).
        foreach (var (dx, dy) in SrsKicks.Get(_current.Kind, from, clockwise: direction > 0))
        {
            var rotated = _current with
            {
                Rotation = newRotation,
                X = _current.X + dx,
                Y = _current.Y + dy,
            };
            if (!Collides(rotated))
            {
                Place(rotated);
                return;
            }
        }
    }

    private void DoHold()
    {
        if (_holdLocked) return;

        if (_held is { } heldKind)
        {
            _held = _current.Kind;
            _current = new ActivePiece(heldKind, Rotation: 0, X: SpawnX(heldKind), Y: SpawnY);
            ResetLockState();
            if (Collides(_current)) IsGameOver = true;
        }
        else
        {
            _held = _current.Kind;
            SpawnNextPiece(); // ставит _holdLocked = false — поэтому ниже снова блокируем
        }
        _holdLocked = true;
    }

    // ------------------------------------------------------------------ ядро

    private void LockCurrentPiece()
    {
        var matrix = PieceDefinitions.Matrix(_current.Kind, _current.Rotation);
        int size = matrix.GetLength(0);
        for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
            {
                if (!matrix[dx, dy]) continue;
                int fx = _current.X + dx, fy = _current.Y + dy;
                if (fy >= 0 && fy < Height && fx >= 0 && fx < Width)
                    Field[fy, fx] = (int)_current.Kind;
            }

        PiecesLocked++;

        int cleared = ClearFullLines();
        if (cleared > 0)
        {
            Lines += cleared;
            Score += cleared switch
            {
                1 => 100,
                2 => 300,
                3 => 500,
                _ => 800,
            } * Level;
        }

        SpawnNextPiece();
    }

    private int ClearFullLines()
    {
        int cleared = 0;
        for (int y = Height - 1; y >= 0; y--)
        {
            bool full = true;
            for (int x = 0; x < Width && full; x++)
                if (Field[y, x] == 0) full = false;

            if (!full) continue;

            cleared++;
            for (int yy = y; yy > 0; yy--)
                for (int x = 0; x < Width; x++)
                    Field[yy, x] = Field[yy - 1, x];
            for (int x = 0; x < Width; x++)
                Field[0, x] = 0;

            y++; // сдвинули строки вниз — эту строку надо проверить заново
        }
        return cleared;
    }

    private void SpawnNextPiece()
    {
        var kind = TakeNextPiece();
        _current = new ActivePiece(kind, Rotation: 0, X: SpawnX(kind), Y: SpawnY);
        _holdLocked = false;
        _gravityCounter = 0;
        ResetLockState();
        if (Collides(_current)) IsGameOver = true;
    }

    private PieceKind TakeNextPiece()
    {
        if (_injected is { } injected) { _injected = null; return injected; }

        if (_bag.Count == 0) RefillBag();
        return _bag.Dequeue();
    }

    // 7-bag: перемешиваем все 7 фигур нашим ГПСЧ — детерминированно при том же seed.
    private void RefillBag()
    {
        var kinds = (PieceKind[])Enum.GetValues(typeof(PieceKind));
        for (int i = kinds.Length - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
        }
        foreach (var kind in kinds)
            _bag.Enqueue(kind);
    }

    private bool Collides(ActivePiece p)
    {
        var matrix = PieceDefinitions.Matrix(p.Kind, p.Rotation);
        int size = matrix.GetLength(0);
        for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
            {
                if (!matrix[dx, dy]) continue;
                int fx = p.X + dx, fy = p.Y + dy;
                if (fx < 0 || fx >= Width || fy >= Height) return true; // стены и пол
                if (fy >= 0 && Field[fy, fx] != 0) return true;         // столкновение с полем
            }
        return false;
    }

    private static int SpawnX(PieceKind kind) => (Width - PieceDefinitions.Size(kind)) / 2;

    // ------------------------------------------------------------------ API для отрисовки (WPF-клиент)

    /// <summary>Ячейка поля в ВИДИМЫХ координатах: y = 0 — верх экрана. 0 = пусто, иначе (int)PieceKind.</summary>
    public int GetCell(int x, int visibleY) => Field[visibleY + HiddenRows, x];

    /// <summary>Позиция и поворот падающей фигуры (координаты поля, y = 0 — верх поля, не экрана).</summary>
    public (PieceKind Kind, int Rotation, int X, int Y) CurrentView =>
        (_current.Kind, _current.Rotation, _current.X, _current.Y);

    /// <summary>Y, куда упала бы текущая фигура при hard drop — для «призрака» на клиенте.</summary>
    public int CurrentGhostY
    {
        get
        {
            var p = _current;
            while (!Collides(p with { Y = p.Y + 1 }))
                p = p with { Y = p.Y + 1 };
            return p.Y;
        }
    }

    /// <summary>Только для тестов: задать фигуру, которая появится при следующей фиксации.</summary>
    internal void InjectNextPiece(PieceKind kind) => _injected = kind;

    // ------------------------------------------------------------------ данные

    private readonly record struct ActivePiece(PieceKind Kind, int Rotation, int X, int Y);
}
