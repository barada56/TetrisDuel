namespace Tetris.Common.Settings;

/// <summary>Действия, для которых пользователь может назначить клавишу.</summary>
public static class ControlActions
{
    public const string MoveLeft = "MoveLeft";
    public const string MoveRight = "MoveRight";
    public const string SoftDrop = "SoftDrop";
    public const string HardDrop = "HardDrop";
    public const string RotateCW = "RotateCW";
    public const string RotateCCW = "RotateCCW";
    public const string Hold = "Hold";
    public const string Pause = "Pause";

    public static readonly IReadOnlyList<string> All = new[]
    {
        MoveLeft, MoveRight, SoftDrop, HardDrop, RotateCW, RotateCCW, Hold, Pause,
    };

    /// <summary>Клавиши по умолчанию (имена совпадают с System.Windows.Input.Key).</summary>
    public static Dictionary<string, string> CreateDefaults() => new(StringComparer.OrdinalIgnoreCase)
    {
        [MoveLeft] = "Left",
        [MoveRight] = "Right",
        [SoftDrop] = "Down",
        [HardDrop] = "Space",
        [RotateCW] = "Up",
        [RotateCCW] = "Z",
        [Hold] = "C",
        [Pause] = "P",
    };
}
