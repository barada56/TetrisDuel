using Tetris.Contracts;

namespace Tetris.Client.Net;

/// <summary>
/// Тексты для пользователя. Сервер присылает только коды ошибок, а формулировки живут на клиенте —
/// поэтому их можно менять и переводить, не трогая сервер.
/// </summary>
public static class ErrorTexts
{
    public static string ForError(string? code) => code switch
    {
        ErrorCodes.NotLoggedIn => "Вы не вошли в систему.",
        ErrorCodes.AlreadyLoggedIn => "Вы уже вошли.",
        ErrorCodes.InvalidNickname => "Некорректный ник.",
        ErrorCodes.NicknameTaken => "Этот ник уже занят другим игроком.",
        ErrorCodes.InvalidSettings => "Недопустимые параметры игры.",
        ErrorCodes.InvalidState => "Сейчас это действие недоступно.",
        ErrorCodes.LobbyNotFound => "Это лобби уже занято или удалено.",
        ErrorCodes.OwnLobby => "Нельзя войти в собственное лобби.",
        ErrorCodes.NoLobby => "У вас нет созданного лобби.",
        ErrorCodes.MatchNotFound => "Матч не найден или уже закончен.",
        null or "" => "Неизвестная ошибка.",
        _ => $"Ошибка сервера: {code}",
    };

    public static string ForReason(string? reason) => reason switch
    {
        EndReasons.GameOver => "Партия закончилась: проиграл тот, у кого поле заполнилось раньше.",
        EndReasons.Disconnected => "Один из игроков отключился.",
        EndReasons.Surrender => "Один из игроков сдался.",
        EndReasons.Timeout => "Один из игроков перестал отвечать.",
        EndReasons.ProtocolViolation => "Один из игроков нарушил правила обмена данными.",
        _ => "",
    };
}
