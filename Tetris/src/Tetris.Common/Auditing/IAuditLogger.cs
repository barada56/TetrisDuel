namespace Tetris.Common.Auditing;

/// <summary>
/// Журнал аудита: кто, что и когда сделал и чем это закончилось (вход, выход, создание лобби и т.п.).
/// Пишется в отдельный файл, не смешивается с обычными логами.
/// Время записи проставляет реализация.
/// </summary>
public interface IAuditLogger
{
    /// <param name="user">Пользователь (ник).</param>
    /// <param name="action">Действие, например "login" или "lobby_created".</param>
    /// <param name="success">Закончилось ли действие успешно.</param>
    /// <param name="details">Необязательные подробности (код ошибки, соперник и т.п.).</param>
    void Record(string user, string action, bool success, string? details = null);
}

/// <summary>Аудит выключен (например, в тестах).</summary>
public sealed class NullAuditLogger : IAuditLogger
{
    public static NullAuditLogger Instance { get; } = new();

    public void Record(string user, string action, bool success, string? details = null)
    {
    }
}
