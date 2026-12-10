using System.Globalization;
using System.Resources;
using Tetris.Common.Settings;

namespace Tetris.Client.Localization;

/// <summary>
/// Локализация интерфейса. Тексты лежат в Resources/Strings.resx (русский, язык по умолчанию)
/// и Resources/Strings.en.resx (английский). Язык выбирается один раз при запуске (<see cref="Apply"/>):
/// после смены языка в настройках нужен перезапуск, поэтому тексты в окнах читаются один раз при создании окна.
/// Технические сообщения (логи, исключения) не переводятся — они предназначены для разработчика.
/// </summary>
public static class Loc
{
    private static readonly ResourceManager Resources =
        new("Tetris.Client.Resources.Strings", typeof(Loc).Assembly);

    /// <summary>
    /// Включает язык ("ru" или "en") для всего приложения: язык текстов (UICulture)
    /// и формат чисел (Culture, например, 1 234 или 1,234). Неизвестный код заменяется языком системы.
    /// </summary>
    public static void Apply(string? language)
    {
        string code = LanguageNames.IsKnown(language) ? language!.ToLowerInvariant() : LanguageNames.Detect();
        var culture = CultureInfo.GetCultureInfo(code == LanguageNames.Russian ? "ru-RU" : "en-US");

        // Default* действуют на потоки, которые создаются позже; текущий поток настраиваем отдельно.
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>Текст по ключу на текущем языке. Если ключа нет, возвращает «[ключ]» — это сразу видно на экране.</summary>
    public static string Get(string key)
    {
        try
        {
            return Resources.GetString(key, CultureInfo.CurrentUICulture) ?? $"[{key}]";
        }
        catch (MissingManifestResourceException)
        {
            return $"[{key}]";
        }
    }

    /// <summary>Текст по ключу с подстановкой аргументов в {0}, {1}, ... по правилам текущего языка.</summary>
    public static string Format(string key, params object[] args)
        => string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
