namespace Tetris.Common.Settings;

/// <summary>Действия, для которых пользователь может назначить клавишу.</summary>
public static class ControlActions
{
    public const string MoveLeft = "MoveLeft";
    public const string MoveRight = "MoveRight";
    public const string SoftDrop = "SoftDrop";
    public const string HardDrop = "HardDrop";
    public const string RotateCW = "RotateCW";

    /// <summary>Вторая клавиша для поворота по часовой стрелке (по умолчанию X, как в Tetr.io). Необязательная.</summary>
    public const string RotateCWAlt = "RotateCWAlt";
    public const string RotateCCW = "RotateCCW";
    public const string Hold = "Hold";
    public const string Pause = "Pause";

    public static readonly IReadOnlyList<string> All = new[]
    {
        MoveLeft, MoveRight, SoftDrop, HardDrop, RotateCW, RotateCWAlt, RotateCCW, Hold, Pause,
    };

    /// <summary>Действия, для которых клавишу можно не назначать.</summary>
    public static bool IsOptional(string action) => action == RotateCWAlt;

    /// <summary>Клавиши по умолчанию (имена совпадают с System.Windows.Input.Key).</summary>
    public static Dictionary<string, string> CreateDefaults() => new(StringComparer.OrdinalIgnoreCase)
    {
        [MoveLeft] = "Left",
        [MoveRight] = "Right",
        [SoftDrop] = "Down",
        [HardDrop] = "Space",
        [RotateCW] = "Up",
        [RotateCWAlt] = "X",
        [RotateCCW] = "Z",
        [Hold] = "C",
        [Pause] = "P",
    };
}
