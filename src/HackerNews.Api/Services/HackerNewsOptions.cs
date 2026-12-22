namespace HackerNews.Api.Services;

public sealed class HackerNewsOptions
{
    public const string SectionName = "HackerNews";

    public string BaseUrl { get; set; } = "https://hacker-news.firebaseio.com/v0/";
    /// <summary>How many of the newest stories to load and cache (the API exposes up to 500).</summary>
    public int MaxStories { get; set; } = 200;
    /// <summary>Upper bound on simultaneous item requests to Hacker News.</summary>
    public int MaxConcurrency { get; set; } = 10;
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromMinutes(5);
    /// <summary>How long a previous successful result may be served after refresh failures.</summary>
    public TimeSpan StaleCacheDuration { get; set; } = TimeSpan.FromMinutes(30);
}
