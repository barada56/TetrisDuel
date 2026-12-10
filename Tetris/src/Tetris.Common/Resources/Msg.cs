using System.Globalization;
using System.Resources;

namespace Tetris.Common.Resources;

/// <summary>
/// Доступ к локализованным сообщениям библиотеки (тексты ошибок валидаторов и хранилища настроек).
/// Язык берётся из CultureInfo.CurrentUICulture: клиент выставляет его при запуске по настройке «Язык».
/// Русский текст лежит в Messages.resx (язык по умолчанию), английский — в Messages.en.resx.
/// </summary>
internal static class Msg
{
    private static readonly ResourceManager Manager =
        new("Tetris.Common.Resources.Messages", typeof(Msg).Assembly);

    /// <summary>Возвращает сообщение по ключу и подставляет аргументы в {0}, {1}, ...</summary>
    public static string Get(string key, params object[] args)
    {
        string template = Manager.GetString(key, CultureInfo.CurrentUICulture) ?? $"[{key}]";
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }
}
