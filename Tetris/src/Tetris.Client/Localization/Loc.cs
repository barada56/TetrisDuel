using System.Globalization;
using System.Resources;
using Tetris.Common.Settings;

namespace Tetris.Client.Localization;

// Локализация. Файлы ресурсов - Tetris.Client\Resources\, Tetris.Common\Resources\
// При запуске приложения считывается язык и регион системы, применяется один раз перед отрисовкой окон
// Изменить язык можно в settings.json или в настройках. Язык интерфейса поменяется только при повторном запуске приложения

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
        // делает русский языком по умолчанию
        var culture = CultureInfo.GetCultureInfo(code == LanguageNames.English ? "en-US" : "ru-RU");

        // Default* действуют на потоки, которые создаются позже; текущий поток настраиваем отдельно.
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    // Метод, используемый для заполнения всех мест с локализируемым текстом
    // Если нет текста для заданного ключа, возвращает [ключ], что сразу видно при проверке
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
