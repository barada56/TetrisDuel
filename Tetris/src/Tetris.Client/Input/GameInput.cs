using System.Windows.Input;
using Tetris.Common.Settings;
using Tetris.Core;

namespace Tetris.Client.Input;

/// <summary>
/// Превращает нажатия клавиш в действия игры по настройкам пользователя, фильтрует автоповтор Windows
/// и добавляет собственный автоповтор по тикам (InputRepeater). Общий для одиночной игры и дуэли.
/// </summary>
public sealed class GameInput
{
    private readonly Dictionary<Key, PlayerAction> _bindings = new();
    private readonly HashSet<Key> _pressed = new();
    private readonly InputRepeater _repeater = new();
    private readonly List<PlayerAction> _pending = new();
    private readonly UserSettings _settings;

    public GameInput(UserSettings settings)
    {
        _settings = settings;

        Bind(ControlActions.MoveLeft, PlayerAction.MoveLeft);
        Bind(ControlActions.MoveRight, PlayerAction.MoveRight);
        Bind(ControlActions.SoftDrop, PlayerAction.SoftDrop);
        Bind(ControlActions.HardDrop, PlayerAction.HardDrop);
        Bind(ControlActions.RotateCW, PlayerAction.RotateCW);
        Bind(ControlActions.RotateCWAlt, PlayerAction.RotateCW);   // вторая клавиша того же поворота (по умолчанию X)
        Bind(ControlActions.RotateCCW, PlayerAction.RotateCCW);
        Bind(ControlActions.Hold, PlayerAction.Hold);

        PauseKey = KeyOf(ControlActions.Pause);
    }

    public Key PauseKey { get; }

    /// <summary>Подпись клавиши для подсказок («←», «SPACE», «C»); «—», если клавиша не назначена.</summary>
    public string Label(string action) => IsBound(action) ? KeyParser.Label(KeyOf(action)) : "—";

    /// <summary>Назначена ли клавиша на действие (дополнительные клавиши можно не назначать).</summary>
    public bool IsBound(string action)
        => _settings.Controls.TryGetValue(action, out string? name) && !string.IsNullOrWhiteSpace(name);

    /// <summary>Регистрирует нажатие. false — это автоповтор Windows (его нужно проигнорировать).</summary>
    public bool Press(Key key) => _pressed.Add(key);

    public bool IsPauseKey(Key key) => key == PauseKey || key == Key.Escape;

    /// <summary>Если клавиша назначена на действие игры — ставит действие в очередь. Возвращает, было ли это действие.</summary>
    public bool TryQueue(Key key)
    {
        if (!_bindings.TryGetValue(key, out PlayerAction action))
            return false;

        _pending.Add(action);
        _repeater.Press(action);
        return true;
    }

    public void Release(Key key)
    {
        _pressed.Remove(key);
        if (_bindings.TryGetValue(key, out PlayerAction action))
            _repeater.Release(action);
    }

    /// <summary>Действия для очередного тика: нажатия плюс автоповтор удерживаемых клавиш.</summary>
    public PlayerAction[] NextTick()
    {
        _repeater.Update(_pending);
        PlayerAction[] actions = _pending.ToArray();
        _pending.Clear();
        return actions;
    }

    /// <summary>Сбрасывает всё удерживаемое (потеря фокуса, новая игра).</summary>
    public void Reset()
    {
        _pressed.Clear();
        _pending.Clear();
        _repeater.Reset();
    }

    private void Bind(string action, PlayerAction playerAction)
    {
        if (IsBound(action))
            _bindings[KeyOf(action)] = playerAction;
    }

    // Настройки уже прошли проверку (SettingsValidator), поэтому разбор клавиш не может завершиться ошибкой.
    private Key KeyOf(string action) => KeyParser.Parse(_settings.Controls[action]);
}
