namespace Tetris.Core;

/// <summary>Действия игрока за один тик. Имена совпадут с Contracts при заморозке протокола v1.</summary>
public enum PlayerAction
{
    None = 0,
    MoveLeft,
    MoveRight,
    SoftDrop,
    HardDrop,
    RotateCW,
    RotateCCW,
    Hold,
}

/// <summary>Один ввод игрока: на каком тике какое действие. Будет частью Replay.</summary>
public readonly record struct InputEvent(int Tick, PlayerAction Action);
