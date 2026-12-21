namespace HackerNews.Api.Models;

/// <summary>A Hacker News story as exposed by this API. <see cref="Url"/> is null for text-only posts (Ask HN, etc.).</summary>
public sealed record Story(int Id, string Title, string? Url, string Author, DateTimeOffset PostedAt)
{
    public string DiscussionUrl => $"https://news.ycombinator.com/item?id={Id}";
}
