namespace HackerNews.Api.Services;

public interface IHackerNewsClient
{
    /// <summary>Ids of the newest stories, newest first.</summary>
    Task<IReadOnlyList<int>> GetNewStoryIdsAsync(CancellationToken ct);

    /// <summary>The item, or null if Hacker News has no such item.</summary>
    Task<HackerNewsItem?> GetItemAsync(int id, CancellationToken ct);
}
