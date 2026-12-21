namespace HackerNews.Api.Services;

/// <summary>Raw item shape from the Hacker News API (Time is unix seconds).</summary>
public sealed record HackerNewsItem(
    int Id,
    string? Type,
    string? Title,
    string? Url,
    string? By,
    long Time,
    bool Deleted,
    bool Dead);
