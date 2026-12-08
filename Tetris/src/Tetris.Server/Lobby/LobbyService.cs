using Tetris.Core;
using Tetris.Server.Players;

namespace Tetris.Server.Lobby;

/// <summary>Незаполненное лобби.</summary>
public sealed class GameLobby
{
    public GameLobby(Guid id, PlayerSession host, GameSettings settings, DateTimeOffset createdUtc)
    {
        Id = id;
        Host = host;
        Settings = settings;
        CreatedUtc = createdUtc;
    }

    public Guid Id { get; }

    public PlayerSession Host { get; }

    public GameSettings Settings { get; }

    public DateTimeOffset CreatedUtc { get; }
}

/// <summary>
/// Хранит список неполных лобби. Когда заходит второй игрок, лобби удаляется.
/// Класс не потокобезопасен: им пользуется только GameService под своей блокировкой.
/// </summary>
public sealed class LobbyService
{
    private readonly Dictionary<Guid, GameLobby> _lobbies = new();
    private readonly Dictionary<string, GameLobby> _byHost = new();

    public int Count => _lobbies.Count;

    /// <summary>Создаёт лобби; возвращает null, если у игрока уже есть своё.</summary>
    public GameLobby? Create(PlayerSession host, GameSettings settings, DateTimeOffset now)
    {
        if (_byHost.ContainsKey(host.ConnectionId))
            return null;

        var lobby = new GameLobby(Guid.NewGuid(), host, settings, now);
        _lobbies[lobby.Id] = lobby;
        _byHost[host.ConnectionId] = lobby;
        return lobby;
    }

    public GameLobby? Get(Guid id) => _lobbies.TryGetValue(id, out var lobby) ? lobby : null;

    /// <summary>Удаляет лобби хоста (отмена, отключение). Возвращает удалённое или null.</summary>
    public GameLobby? RemoveByHost(string hostConnectionId)
    {
        if (!_byHost.Remove(hostConnectionId, out var lobby))
            return null;

        _lobbies.Remove(lobby.Id);
        return lobby;
    }

    public void Remove(GameLobby lobby)
    {
        _lobbies.Remove(lobby.Id);
        _byHost.Remove(lobby.Host.ConnectionId);
    }

    public IReadOnlyList<GameLobby> All()
        => _lobbies.Values.OrderBy(l => l.CreatedUtc).ToList();
}
