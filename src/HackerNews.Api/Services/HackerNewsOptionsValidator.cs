using Microsoft.Extensions.Options;

namespace HackerNews.Api.Services;

public sealed class HackerNewsOptionsValidator : IValidateOptions<HackerNewsOptions>
{
    public ValidateOptionsResult Validate(string? name, HackerNewsOptions options)
    {
        var failures = new List<string>();

        // Relative endpoint paths require a trailing slash to resolve under the configured API base path.
        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps) ||
            !options.BaseUrl.EndsWith("/", StringComparison.Ordinal))
        {
            failures.Add("HackerNews:BaseUrl must be an absolute HTTP(S) URL ending with '/'.");
        }

        if (options.MaxStories is < 1 or > 500)
            failures.Add("HackerNews:MaxStories must be between 1 and 500.");

        if (options.MaxConcurrency < 1)
            failures.Add("HackerNews:MaxConcurrency must be at least 1.");

        if (options.CacheDuration <= TimeSpan.Zero)
            failures.Add("HackerNews:CacheDuration must be greater than zero.");

        if (options.StaleCacheDuration < TimeSpan.Zero)
            failures.Add("HackerNews:StaleCacheDuration cannot be negative.");

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
