using HackerNews.Api.Services;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests;

public class HackerNewsOptionsValidatorTests
{
    private readonly HackerNewsOptionsValidator _validator = new();

    [Fact]
    public void Accepts_valid_options()
    {
        var result = _validator.Validate(Options.DefaultName, new HackerNewsOptions());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("not a url", 200, 10, 300, 1800)]
    [InlineData("https://example.com/v0/", 501, 10, 300, 1800)]
    [InlineData("https://example.com/v0/", 200, 0, 300, 1800)]
    [InlineData("https://example.com/v0/", 200, 10, 0, 1800)]
    [InlineData("https://example.com/v0/", 200, 10, 300, -1)]
    public void Rejects_invalid_options(
        string baseUrl,
        int maxStories,
        int maxConcurrency,
        int cacheDurationSeconds,
        int staleCacheDurationSeconds)
    {
        var options = new HackerNewsOptions
        {
            BaseUrl = baseUrl,
            MaxStories = maxStories,
            MaxConcurrency = maxConcurrency,
            CacheDuration = TimeSpan.FromSeconds(cacheDurationSeconds),
            StaleCacheDuration = TimeSpan.FromSeconds(staleCacheDurationSeconds)
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Failures ?? []);
    }

    [Theory]
    [InlineData("ftp://example.com/v0/")]
    [InlineData("https://example.com/v0")]
    public void Rejects_non_http_or_non_base_urls(string baseUrl)
    {
        var options = new HackerNewsOptions { BaseUrl = baseUrl };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? [], failure => failure.Contains("BaseUrl", StringComparison.Ordinal));
    }
}
