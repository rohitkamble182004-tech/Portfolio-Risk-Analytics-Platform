namespace PortfolioRisk.Api.Hubs;

/// <summary>
/// Tracks SignalR hub connections per user and per-connection (symbol, interval) watches
/// so Python ref-counted /subscriptions is called once per browser connection per symbol
/// (N browsers => 1 upstream subscription), and so a user cannot open unlimited connections.
/// </summary>
public sealed class MarketHubConnectionLimiter
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, HashSet<string>> _connectionsByUser = new();
    private readonly Dictionary<string, (Guid UserId, HashSet<string> Watches)> _connections = new(StringComparer.Ordinal);
    private readonly int _maxConnectionsPerUser;

    public MarketHubConnectionLimiter(int maxConnectionsPerUser)
    {
        _maxConnectionsPerUser = Math.Max(1, maxConnectionsPerUser);
    }

    public int MaxConnectionsPerUser => _maxConnectionsPerUser;

    public bool TryAddConnection(Guid userId, string connectionId)
    {
        lock (_gate)
        {
            if (!_connectionsByUser.TryGetValue(userId, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                _connectionsByUser[userId] = set;
            }
            if (!set.Contains(connectionId) && set.Count >= _maxConnectionsPerUser) return false;
            set.Add(connectionId);
            if (!_connections.ContainsKey(connectionId))
                _connections[connectionId] = (userId, new HashSet<string>(StringComparer.Ordinal));
            return true;
        }
    }

    /// <summary>
    /// Registers a (symbol, interval) watch. Returns true only when this connection needs
    /// to acquire an upstream refcount for the symbol (first interval watched on this connection).
    /// </summary>
    public bool TryAddWatch(string connectionId, string symbol, string interval)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var entry)) return false;
            var normalized = WatchKey(symbol, interval);
            if (entry.Watches.Contains(normalized)) return false;
            var needsUpstream = !HasSymbol(entry.Watches, symbol);
            entry.Watches.Add(normalized);
            return needsUpstream;
        }
    }

    /// <summary>
    /// Releases a (symbol, interval) watch. Returns true only when this connection has no
    /// remaining intervals for that symbol (last watcher on this connection => release upstream).
    /// </summary>
    public bool TryRemoveWatch(string connectionId, string symbol, string interval)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var entry)) return false;
            if (!entry.Watches.Remove(WatchKey(symbol, interval))) return false;
            return !HasSymbol(entry.Watches, symbol);
        }
    }

    /// <summary>Removes a connection and returns the distinct symbols whose upstream refcount must be released.</summary>
    public IReadOnlyList<string> RemoveConnection(string connectionId)
    {
        lock (_gate)
        {
            if (!_connections.Remove(connectionId, out var entry)) return [];
            if (_connectionsByUser.TryGetValue(entry.UserId, out var set))
            {
                set.Remove(connectionId);
                if (set.Count == 0) _connectionsByUser.Remove(entry.UserId);
            }
            return entry.Watches
                .Select(w => w[..w.LastIndexOf(':')])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();
        }
    }

    public int ConnectionCount(Guid userId)
    {
        lock (_gate)
        {
            return _connectionsByUser.TryGetValue(userId, out var set) ? set.Count : 0;
        }
    }

    private static string WatchKey(string symbol, string interval) =>
        $"{symbol.ToUpperInvariant()}:{interval.ToLowerInvariant()}";

    private static bool HasSymbol(HashSet<string> watches, string symbol)
    {
        var prefix = $"{symbol.ToUpperInvariant()}:";
        return watches.Any(w => w.StartsWith(prefix, StringComparison.Ordinal));
    }
}
