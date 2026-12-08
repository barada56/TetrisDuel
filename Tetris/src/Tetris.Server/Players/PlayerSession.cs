namespace Tetris.Server.Players;

public enum PlayerState
{
    /// <summary>Смотрит список лобби.</summary>
    Browsing,

    /// <summary>Создал лобби и ждёт соперника.</summary>
    Hosting,

    /// <summary>Играет матч.</summary>
    InMatch,
}

/// <summary>Вошедший в систему игрок (одно подключение = один игрок).</summary>
public sealed class PlayerSession
{
    public PlayerSession(string connectionId, string nick)
    {
        ConnectionId = connectionId;
        Nick = nick;
    }

    public string ConnectionId { get; }

    public string Nick { get; }

    public PlayerState State { get; set; } = PlayerState.Browsing;
}
