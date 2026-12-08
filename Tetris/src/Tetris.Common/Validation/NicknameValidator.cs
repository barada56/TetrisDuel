using System.Text.RegularExpressions;

namespace Tetris.Common.Validation;

/// <summary>
/// Проверка ника игрока. Используется и клиентом (чтобы сразу показать ошибку),
/// и сервером (потому что клиенту доверять нельзя).
/// </summary>
public static class NicknameValidator
{
    public const int MinLength = 3;
    public const int MaxLength = 16;

    // Допустимые символы: буквы любого алфавита, цифры, «_» и «-».
    private static readonly Regex AllowedChars =
        new(@"^[\p{L}\p{N}_-]+$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Начинается и заканчивается буквой или цифрой.
    private static readonly Regex Edges =
        new(@"^[\p{L}\p{N}].*[\p{L}\p{N}]$", RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.Singleline);

    public static ValidationResult Validate(string? nickname)
    {
        var result = new ValidationResult();

        if (string.IsNullOrWhiteSpace(nickname))
        {
            result.Add("Ник не может быть пустым.");
            return result;
        }

        if (nickname.Length < MinLength || nickname.Length > MaxLength)
            result.Add($"Ник должен содержать от {MinLength} до {MaxLength} символов.");

        if (!AllowedChars.IsMatch(nickname))
            result.Add("Ник может содержать только буквы, цифры, «_» и «-» (без пробелов).");
        else if (nickname.Length >= MinLength && !Edges.IsMatch(nickname))
            result.Add("Ник должен начинаться и заканчиваться буквой или цифрой.");

        return result;
    }
}
