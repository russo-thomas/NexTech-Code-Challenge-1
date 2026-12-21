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
    IOptions<HackerNewsOptions> options) : IStoryService
{
    private const string CacheKey = "newest-stories";

    private readonly HackerNewsOptions _options = options.Value;
    private readonly SemaphoreSlim _loadLock = new(1, 1); // prevents a cache stampede on expiry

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

        await _loadLock.WaitAsync(ct);
        try
        {
            // Another caller may have populated the cache while we waited.
            if (cache.TryGetValue(CacheKey, out cached) && cached is not null)
                return cached;

            var stories = await LoadStoriesAsync(ct);
            cache.Set(CacheKey, stories, _options.CacheDuration);
            return stories;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private async Task<IReadOnlyList<Story>> LoadStoriesAsync(CancellationToken ct)
    {
        var ids = await client.GetNewStoryIdsAsync(ct);

        using var throttle = new SemaphoreSlim(_options.MaxConcurrency);
        var fetches = ids.Take(_options.MaxStories).Select(async id =>
        {
            await throttle.WaitAsync(ct);
            try
            {
                return await client.GetItemAsync(id, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException)
            {
                return null; // one bad item shouldn't fail the whole list
            }
            catch (OperationCanceledException)
            {
                return null; // an upstream timeout should not fail the whole list
            }
            finally
            {
                throttle.Release();
            }
        });

        var items = await Task.WhenAll(fetches); // Task.WhenAll preserves order => newest first
        return items.Where(IsDisplayableStory)
            .Select(TryToStory)
            .Where(story => story is not null)
            .Select(story => story!)
            .ToList();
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
            return null;
        }
    }

    /// <summary>Only absolute http(s) URLs are exposed, so the UI can never render a javascript: link.</summary>
    private static string? NormalizeUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri
            : null;
}
