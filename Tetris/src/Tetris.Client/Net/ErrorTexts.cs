using Tetris.Client.Localization;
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
        ErrorCodes.NotLoggedIn => Loc.Get("Error.NotLoggedIn"),
        ErrorCodes.AlreadyLoggedIn => Loc.Get("Error.AlreadyLoggedIn"),
        ErrorCodes.InvalidNickname => Loc.Get("Error.InvalidNickname"),
        ErrorCodes.NicknameTaken => Loc.Get("Error.NicknameTaken"),
        ErrorCodes.InvalidSettings => Loc.Get("Error.InvalidSettings"),
        ErrorCodes.InvalidState => Loc.Get("Error.InvalidState"),
        ErrorCodes.LobbyNotFound => Loc.Get("Error.LobbyNotFound"),
        ErrorCodes.OwnLobby => Loc.Get("Error.OwnLobby"),
        ErrorCodes.NoLobby => Loc.Get("Error.NoLobby"),
        ErrorCodes.MatchNotFound => Loc.Get("Error.MatchNotFound"),
        null or "" => Loc.Get("Error.Unknown"),
        _ => Loc.Format("Error.Server", code),
    };

    public static string ForReason(string? reason) => reason switch
    {
        EndReasons.GameOver => Loc.Get("Reason.GameOver"),
        EndReasons.TimeUp => Loc.Get("Reason.TimeUp"),
        EndReasons.Disconnected => Loc.Get("Reason.Disconnected"),
        EndReasons.Surrender => Loc.Get("Reason.Surrender"),
        EndReasons.Timeout => Loc.Get("Reason.Timeout"),
        EndReasons.ProtocolViolation => Loc.Get("Reason.ProtocolViolation"),
        _ => "",
    };
}
