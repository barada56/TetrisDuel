namespace Tetris.Server.Players;

/// <summary>
/// Список вошедших игроков. Ник уникален без учёта регистра.
/// Класс не потокобезопасен: им пользуется только GameService под своей блокировкой.
/// </summary>
public sealed class PlayerRegistry
{
    private readonly Dictionary<string, PlayerSession> _byConnection = new();
    private readonly HashSet<string> _nicks = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _byConnection.Count;

    public bool TryAdd(string connectionId, string nick, out PlayerSession? session)
    {
        session = null;
        if (_byConnection.ContainsKey(connectionId) || !_nicks.Add(nick))
            return false;

        session = new PlayerSession(connectionId, nick);
        _byConnection[connectionId] = session;
        return true;
    }

    public PlayerSession? Get(string connectionId)
        => _byConnection.TryGetValue(connectionId, out var session) ? session : null;

    public PlayerSession? Remove(string connectionId)
    {
        if (!_byConnection.Remove(connectionId, out var session))
            return null;

        _nicks.Remove(session.Nick);
        return session;
    }
}
