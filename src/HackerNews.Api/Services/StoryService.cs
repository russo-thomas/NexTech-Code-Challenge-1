using System.Text.Json;
using HackerNews.Api.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Services;

/// <summary>
/// Loads the newest stories from Hacker News once per cache window, then serves
/// search and paging from memory so user interactions never hit the upstream API.
/// </summary>
public sealed class StoryService(
    IHackerNewsClient client,
    IMemoryCache cache,
    IOptions<HackerNewsOptions> options,
    ILogger<StoryService> logger) : IStoryService
{
    private const string CacheKey = "newest-stories";

    private readonly HackerNewsOptions _options = options.Value;
    private readonly SemaphoreSlim _loadLock = new(1, 1); // prevents a cache stampede on expiry
    // Kept separately from the expiring cache so a recent complete result can cover an upstream outage.
    private CachedStories? _lastSuccessful;

    public async Task<PagedResult<Story>> GetNewestAsync(int page, int pageSize, string? search, CancellationToken ct)
    {
        var stories = await GetCachedStoriesAsync(ct);

        IEnumerable<Story> matches = stories;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            matches = matches.Where(s => s.Title.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = matches.ToList();
        var offset = (long)(page - 1) * pageSize;
        var items = offset >= filtered.Count
            ? []
            : filtered.Skip((int)offset).Take(pageSize).ToList();
        return new PagedResult<Story>(items, page, pageSize, filtered.Count);
    }

    private async Task<IReadOnlyList<Story>> GetCachedStoriesAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<Story>? cached) && cached is not null)
            return cached;

        // Serialize refreshes, then check again because another request may have refreshed while we waited.
        await _loadLock.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(CacheKey, out cached) && cached is not null)
                return cached;

            StoryLoadResult loadResult;
            try
            {
                loadResult = await LoadStoriesAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // A disconnected caller should not receive stale data in place of cancellation.
                throw;
            }
            catch (Exception ex) when (IsUpstreamFailure(ex))
            {
                if (_options.StaleCacheDuration > TimeSpan.Zero && _lastSuccessful is { } stale)
                {
                    var staleRemaining = _options.StaleCacheDuration - (DateTimeOffset.UtcNow - stale.LoadedAt);
                    if (staleRemaining > TimeSpan.Zero)
                    {
                        // Back off refresh attempts without allowing stale responses past their configured expiry.
                        var retryAfter = staleRemaining < _options.CacheDuration
                            ? staleRemaining
                            : _options.CacheDuration;
                        cache.Set(CacheKey, stale.Stories, retryAfter);
                        logger.LogWarning(
                            ex,
                            "Hacker News refresh failed; serving cached stories from {LoadedAt}.",
                            stale.LoadedAt);
                        return stale.Stories;
                    }
                }

                throw;
            }

            var loadedAt = DateTimeOffset.UtcNow;
            cache.Set(CacheKey, loadResult.Stories, _options.CacheDuration);
            // Partial results are useful briefly, but only complete loads replace the outage fallback snapshot.
            if (!loadResult.HasItemFailures)
                _lastSuccessful = new CachedStories(loadResult.Stories, loadedAt);
            return loadResult.Stories;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private async Task<StoryLoadResult> LoadStoriesAsync(CancellationToken ct)
    {
        var ids = await client.GetNewStoryIdsAsync(ct);

        // Keep upstream fan-out bounded; individual item failures are tracked for fallback decisions below.
        using var throttle = new SemaphoreSlim(_options.MaxConcurrency);
        var fetches = ids.Take(_options.MaxStories).Select(async id =>
        {
            await throttle.WaitAsync(ct);
            try
            {
                return new ItemFetchResult(await client.GetItemAsync(id, ct), Failed: false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Preserve caller cancellation; only upstream timeouts are treated as item failures.
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException)
            {
                logger.LogWarning(ex, "Failed to fetch Hacker News story {StoryId}; skipping it.", id);
                return new ItemFetchResult(null, Failed: true);
            }
            catch (OperationCanceledException ex)
            {
                logger.LogWarning(ex, "Hacker News timed out fetching story {StoryId}; skipping it.", id);
                return new ItemFetchResult(null, Failed: true);
            }
            finally
            {
                throttle.Release();
            }
        });

        var fetchResults = await Task.WhenAll(fetches); // Task.WhenAll preserves order => newest first
        // Null items can be legitimately deleted; only an all-request failure indicates an upstream outage.
        if (fetchResults.Length > 0 && fetchResults.All(result => result.Failed))
            throw new HttpRequestException("All Hacker News story item requests failed.");

        var stories = fetchResults.Select(result => result.Item)
            .Where(IsDisplayableStory)
            .Select(TryToStory)
            .Where(story => story is not null)
            .Select(story => story!)
            .ToList();
        return new StoryLoadResult(stories, fetchResults.Any(result => result.Failed));
    }

    private static bool IsDisplayableStory(HackerNewsItem? item) =>
        item is { Type: "story", Deleted: false, Dead: false } && !string.IsNullOrWhiteSpace(item.Title);

    private static Story? TryToStory(HackerNewsItem? item)
    {
        if (item is null)
            return null;

        try
        {
            return new Story(
                item.Id,
                item.Title!.Trim(),
                NormalizeUrl(item.Url),
                item.By ?? "unknown",
                DateTimeOffset.FromUnixTimeSeconds(item.Time));
        }
        catch (ArgumentOutOfRangeException)
        {
            // Ignore malformed timestamps without failing the rest of the feed.
            return null;
        }
    }

    /// <summary>Only absolute http(s) URLs are exposed, so the UI can never render a javascript: link.</summary>
    private static string? NormalizeUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri
            : null;

    private static bool IsUpstreamFailure(Exception exception) =>
        exception is HttpRequestException or JsonException or OperationCanceledException;

    private sealed record ItemFetchResult(HackerNewsItem? Item, bool Failed);

    private sealed record StoryLoadResult(IReadOnlyList<Story> Stories, bool HasItemFailures);

    private sealed record CachedStories(IReadOnlyList<Story> Stories, DateTimeOffset LoadedAt);
}
