using System.Collections.Concurrent;

namespace FlyleafLib.Online;

/// <summary>
/// Small in-memory cache for search results, shared by every player instance.
/// Positive entries keep a found list; negative entries stop repeated requests
/// for titles the site does not know (they expire much faster).
/// </summary>
public sealed class SubtitleCatCache
{
    private sealed record Entry(DateTimeOffset Expires, IReadOnlyList<SubtitleCatCandidate> Items, bool Negative);

    /// <summary>Hard cap: long unattended playback must not grow the cache without bound.</summary>
    private const int MaxEntries = 500;

    public static SubtitleCatCache Shared { get; } = new();

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public bool TryGet(string query, out IReadOnlyList<SubtitleCatCandidate> items, out bool negative)
    {
        items = [];
        negative = false;

        if (string.IsNullOrWhiteSpace(query))
            return false;

        string key = Key(query);
        if (!_entries.TryGetValue(key, out Entry entry))
            return false;

        if (entry.Expires <= DateTimeOffset.UtcNow)
        {
            _entries.TryRemove(key, out _);
            return false;
        }

        items = entry.Items;
        negative = entry.Negative;
        return true;
    }

    public void Put(string query, IReadOnlyList<SubtitleCatCandidate> items, TimeSpan ttl)
    {
        if (string.IsNullOrWhiteSpace(query) || items.Count == 0)
            return;

        Store(Key(query), new Entry(DateTimeOffset.UtcNow.Add(ttl), items, false));
    }

    public void PutNegative(string query, TimeSpan ttl)
    {
        if (string.IsNullOrWhiteSpace(query))
            return;

        Store(Key(query), new Entry(DateTimeOffset.UtcNow.Add(ttl), [], true));
    }

    private void Store(string key, Entry entry)
    {
        _entries[key] = entry;

        if (_entries.Count <= MaxEntries)
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach ((string k, Entry e) in _entries)
            if (e.Expires <= now)
                _entries.TryRemove(k, out _);

        while (_entries.Count > MaxEntries)
        {
            string oldest = "";
            DateTimeOffset best = DateTimeOffset.MaxValue;
            foreach ((string k, Entry e) in _entries)
                if (e.Expires < best)
                {
                    best = e.Expires;
                    oldest = k;
                }

            if (oldest.Length == 0 || !_entries.TryRemove(oldest, out _))
                break;
        }
    }

    public void Clear() => _entries.Clear();

    private static string Key(string query) => query.Trim().ToLowerInvariant();
}
