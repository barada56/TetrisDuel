using System.Windows.Input;

namespace Tetris.Client.Input;

/// <summary>Преобразование имён клавиш из файла настроек в System.Windows.Input.Key.</summary>
public static class KeyParser
{
    public static bool TryParse(string? name, out Key key)
    {
        key = Key.None;

        // Числа вроде "5" Enum.TryParse принял бы за значение перечисления — требуем именно имя клавиши.
        if (string.IsNullOrWhiteSpace(name) || int.TryParse(name, out _))
            return false;

        if (!Enum.TryParse(name.Trim(), ignoreCase: true, out Key parsed)
            || !Enum.IsDefined(typeof(Key), parsed)
            || parsed == Key.None)
            return false;

        key = parsed;
        return true;
    }

    public static bool IsKnown(string name) => TryParse(name, out _);

    public static Key Parse(string name)
        => TryParse(name, out Key key) ? key : throw new FormatException($"Неизвестная клавиша: {name}");

    /// <summary>Короткая подпись клавиши для подсказок в интерфейсе.</summary>
    public static string Label(Key key) => key switch
    {
        Key.Left => "←",
        Key.Right => "→",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Space => "SPACE",
        Key.Return => "ENTER",
        _ => key.ToString().ToUpperInvariant(),
    };
}
