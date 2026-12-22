using HackerNews.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests;

public class StoryServiceTests
{
    private static StoryService CreateSut(
        IHackerNewsClient client,
        int maxStories = 200,
        TimeSpan? cacheDuration = null,
        TimeSpan? staleCacheDuration = null) =>
        new(client,
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new HackerNewsOptions
            {
                MaxStories = maxStories,
                MaxConcurrency = 4,
                CacheDuration = cacheDuration ?? TimeSpan.FromMinutes(5),
                StaleCacheDuration = staleCacheDuration ?? TimeSpan.FromMinutes(30)
            }),
            NullLogger<StoryService>.Instance);

    private static FakeHackerNewsClient ClientWithStories(int count)
    {
        var client = new FakeHackerNewsClient();
        for (var id = count; id >= 1; id--) client.AddStory(id); // newest (highest id) first
        return client;
    }

    [Fact]
    public async Task Excludes_deleted_dead_non_story_missing_and_untitled_items()
    {
        var client = new FakeHackerNewsClient()
            .AddStory(1)
            .AddStory(2, deleted: true)
            .AddStory(3, dead: true)
            .AddStory(4, type: "job")
            .AddMissing(5)
            .AddStory(6, title: "   ")
            .AddStory(7);

        var result = await CreateSut(client).GetNewestAsync(1, 20, null, default);

        Assert.Equal([1, 7], result.Items.Select(s => s.Id));
    }

    [Fact]
    public async Task Story_without_url_has_null_url_and_is_still_returned()
    {
        var client = new FakeHackerNewsClient().AddStory(1, title: "Ask HN: anything?", url: null);

        var result = await CreateSut(client).GetNewestAsync(1, 20, null, default);

        var story = Assert.Single(result.Items);
        Assert.Null(story.Url);
        Assert.Equal("https://news.ycombinator.com/item?id=1", story.DiscussionUrl);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com/file")]
    public async Task Non_http_urls_are_dropped(string badUrl)
    {
        var client = new FakeHackerNewsClient().AddStory(1, url: badUrl);

        var result = await CreateSut(client).GetNewestAsync(1, 20, null, default);

        Assert.Null(Assert.Single(result.Items).Url);
    }

    [Fact]
    public async Task Preserves_newest_first_order()
    {
        var result = await CreateSut(ClientWithStories(5)).GetNewestAsync(1, 20, null, default);

        Assert.Equal([5, 4, 3, 2, 1], result.Items.Select(s => s.Id));
    }

    [Fact]
    public async Task Search_is_case_insensitive_and_trims_whitespace()
    {
        var client = new FakeHackerNewsClient()
            .AddStory(1, title: "Rust 2.0 released")
            .AddStory(2, title: "Show HN: my Angular app")
            .AddStory(3, title: "Why I love RUST");

        var result = await CreateSut(client).GetNewestAsync(1, 20, "  rust ", default);

        Assert.Equal([1, 3], result.Items.Select(s => s.Id));
        Assert.Equal(2, result.TotalCount);
    }

    [Fact]
    public async Task Search_with_no_matches_returns_empty_page()
    {
        var result = await CreateSut(ClientWithStories(3)).GetNewestAsync(1, 20, "zzz", default);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
    }

    [Fact]
    public async Task Paging_returns_the_requested_slice_and_totals()
    {
        var sut = CreateSut(ClientWithStories(45));

        var last = await sut.GetNewestAsync(3, 20, null, default);

        Assert.Equal(5, last.Items.Count);
        Assert.Equal(45, last.TotalCount);
        Assert.Equal(3, last.TotalPages);
        Assert.Equal(5, last.Items[0].Id); // items 41..45 of newest-first => ids 5..1
    }

    [Fact]
    public async Task Page_beyond_the_end_returns_no_items_but_keeps_totals()
    {
        var result = await CreateSut(ClientWithStories(10)).GetNewestAsync(9, 20, null, default);

        Assert.Empty(result.Items);
        Assert.Equal(10, result.TotalCount);
    }

    [Fact]
    public async Task Extreme_page_value_does_not_overflow()
    {
        var result = await CreateSut(ClientWithStories(10))
            .GetNewestAsync(int.MaxValue, 100, null, default);

        Assert.Empty(result.Items);
        Assert.Equal(10, result.TotalCount);
    }

    [Fact]
    public async Task Upstream_timeout_is_excluded_without_failing_the_page()
    {
        var client = new FakeHackerNewsClient()
            .AddStory(1)
            .AddTimeout(2)
            .AddStory(3);

        var result = await CreateSut(client).GetNewestAsync(1, 20, null, default);

        Assert.Equal([1, 3], result.Items.Select(s => s.Id));
    }

    [Fact]
    public async Task Invalid_timestamp_is_excluded()
    {
        var client = new FakeHackerNewsClient()
            .AddStory(1)
            .AddStory(2, time: long.MaxValue);

        var result = await CreateSut(client).GetNewestAsync(1, 20, null, default);

        Assert.Equal([1], result.Items.Select(s => s.Id));
    }

    [Fact]
    public async Task Only_loads_up_to_MaxStories()
    {
        var client = ClientWithStories(50);

        var result = await CreateSut(client, maxStories: 12).GetNewestAsync(1, 100, null, default);

        Assert.Equal(12, result.TotalCount);
        Assert.Equal(12, client.ItemCalls);
    }

    [Fact]
    public async Task Caches_stories_across_calls()
    {
        var client = ClientWithStories(5);
        var sut = CreateSut(client);

        await sut.GetNewestAsync(1, 20, null, default);
        await sut.GetNewestAsync(1, 20, "story", default);
        await sut.GetNewestAsync(2, 2, null, default);

        Assert.Equal(1, client.IdsCalls);
        Assert.Equal(5, client.ItemCalls);
    }

    [Fact]
    public async Task Reloads_stories_after_cache_expiry()
    {
        var client = ClientWithStories(1);
        var sut = CreateSut(client, cacheDuration: TimeSpan.FromMilliseconds(50));

        var initial = await sut.GetNewestAsync(1, 20, null, default);
        client.AddStory(2);
        await Task.Delay(TimeSpan.FromMilliseconds(150));
        var refreshed = await sut.GetNewestAsync(1, 20, null, default);

        Assert.Equal([1], initial.Items.Select(story => story.Id));
        Assert.Equal([1, 2], refreshed.Items.Select(story => story.Id));
        Assert.Equal(2, client.IdsCalls);
    }

    [Fact]
    public async Task Serves_recent_stale_stories_when_refresh_fails()
    {
        var client = ClientWithStories(2);
        var sut = CreateSut(
            client,
            cacheDuration: TimeSpan.FromMilliseconds(50),
            staleCacheDuration: TimeSpan.FromSeconds(5));

        var initial = await sut.GetNewestAsync(1, 20, null, default);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        client.FailIdsRequest = true;

        var stale = await sut.GetNewestAsync(1, 20, null, default);
        var staleAgain = await sut.GetNewestAsync(1, 20, null, default);

        Assert.Equal(initial.Items.Select(story => story.Id), stale.Items.Select(story => story.Id));
        Assert.Equal(stale.Items.Select(story => story.Id), staleAgain.Items.Select(story => story.Id));
        Assert.Equal(2, client.IdsCalls);
    }

    [Fact]
    public async Task Serves_stale_stories_when_every_item_refresh_fails()
    {
        var client = ClientWithStories(2);
        var sut = CreateSut(
            client,
            cacheDuration: TimeSpan.FromMilliseconds(50),
            staleCacheDuration: TimeSpan.FromSeconds(5));

        var initial = await sut.GetNewestAsync(1, 20, null, default);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        client.FailItemRequests = true;

        var stale = await sut.GetNewestAsync(1, 20, null, default);

        Assert.Equal(initial.Items.Select(story => story.Id), stale.Items.Select(story => story.Id));
        Assert.Equal(2, client.IdsCalls);
        Assert.Equal(4, client.ItemCalls);
    }

    [Fact]
    public async Task Partial_refresh_does_not_replace_the_last_complete_stale_snapshot()
    {
        var client = ClientWithStories(2);
        var sut = CreateSut(
            client,
            cacheDuration: TimeSpan.FromMilliseconds(50),
            staleCacheDuration: TimeSpan.FromSeconds(5));

        var initial = await sut.GetNewestAsync(1, 20, null, default);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        client.TimeoutItemRequestId = 2;
        var partial = await sut.GetNewestAsync(1, 20, null, default);

        Assert.Equal([1], partial.Items.Select(story => story.Id));

        await Task.Delay(TimeSpan.FromMilliseconds(100));
        client.FailIdsRequest = true;
        var stale = await sut.GetNewestAsync(1, 20, null, default);

        Assert.Equal(initial.Items.Select(story => story.Id), stale.Items.Select(story => story.Id));
    }

    [Fact]
    public async Task Does_not_serve_stale_stories_after_stale_window_expires()
    {
        var client = ClientWithStories(1);
        var sut = CreateSut(
            client,
            cacheDuration: TimeSpan.FromMilliseconds(40),
            staleCacheDuration: TimeSpan.FromMilliseconds(40));

        await sut.GetNewestAsync(1, 20, null, default);
        await Task.Delay(TimeSpan.FromMilliseconds(120));
        client.FailIdsRequest = true;

        await Assert.ThrowsAsync<HttpRequestException>(() => sut.GetNewestAsync(1, 20, null, default));
    }

    [Fact]
    public async Task Concurrent_first_requests_trigger_a_single_upstream_load()
    {
        var client = ClientWithStories(5);
        client.Latency = TimeSpan.FromMilliseconds(50);
        var sut = CreateSut(client);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => sut.GetNewestAsync(1, 20, null, default)));

        Assert.Equal(1, client.IdsCalls);
    }
}
