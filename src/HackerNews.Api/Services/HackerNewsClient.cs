using System.Net.Http.Json;

namespace HackerNews.Api.Services;

public sealed class HackerNewsClient(IHttpClientFactory httpClientFactory) : IHackerNewsClient
{
    public const string HttpClientName = "HackerNews";

    public async Task<IReadOnlyList<int>> GetNewStoryIdsAsync(CancellationToken ct)
    {
        var http = httpClientFactory.CreateClient(HttpClientName);
        var ids = await http.GetFromJsonAsync<List<int>>("newstories.json", ct);
        return ids ?? [];
    }

    public Task<HackerNewsItem?> GetItemAsync(int id, CancellationToken ct)
    {
        var http = httpClientFactory.CreateClient(HttpClientName);
        return http.GetFromJsonAsync<HackerNewsItem>($"item/{id}.json", ct);
    }
}
