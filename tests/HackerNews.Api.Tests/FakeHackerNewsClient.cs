using HackerNews.Api.Services;

namespace HackerNews.Api.Tests;

/// <summary>In-memory stand-in for Hacker News. Ids are returned in the order they were added (newest first).</summary>
internal sealed class FakeHackerNewsClient : IHackerNewsClient
{
    private readonly List<int> _ids = [];
    private readonly Dictionary<int, HackerNewsItem> _items = [];
    private readonly HashSet<int> _timeouts = [];
    private int _idsCalls;
    private int _itemCalls;

    public int IdsCalls => Volatile.Read(ref _idsCalls);
    public int ItemCalls => Volatile.Read(ref _itemCalls);
    public TimeSpan Latency { get; set; } = TimeSpan.Zero;
    public bool FailIdsRequest { get; set; }
    public bool FailItemRequests { get; set; }
    public int? TimeoutItemRequestId { get; set; }

    public FakeHackerNewsClient AddStory(
        int id,
        string? title = null,
        string? url = "default",
        string type = "story",
        bool deleted = false,
        bool dead = false,
        long time = 1_700_000_000)
    {
        _ids.Add(id);
        _items[id] = new HackerNewsItem(
            id, type, title ?? $"Story {id}",
            url == "default" ? $"https://example.com/{id}" : url,
            "alice", time == 1_700_000_000 ? time + id : time, deleted, dead);
        return this;
    }

    public FakeHackerNewsClient AddTimeout(int id)
    {
        _ids.Add(id);
        _timeouts.Add(id);
        return this;
    }

    /// <summary>An id that Hacker News lists but whose item payload is null.</summary>
    public FakeHackerNewsClient AddMissing(int id)
    {
        _ids.Add(id);
        return this;
    }

    public async Task<IReadOnlyList<int>> GetNewStoryIdsAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _idsCalls);
        if (Latency > TimeSpan.Zero) await Task.Delay(Latency, ct);
        if (FailIdsRequest) throw new HttpRequestException("Simulated upstream failure.");
        return _ids.ToList();
    }

    public async Task<HackerNewsItem?> GetItemAsync(int id, CancellationToken ct)
    {
        Interlocked.Increment(ref _itemCalls);
        if (FailItemRequests || _timeouts.Contains(id) || TimeoutItemRequestId == id)
            throw new TaskCanceledException("Upstream timed out.");
        return await Task.FromResult(_items.GetValueOrDefault(id));
    }
}
