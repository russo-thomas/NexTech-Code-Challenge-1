using HackerNews.Api.Models;

namespace HackerNews.Api.Services;

public interface IStoryService
{
    Task<PagedResult<Story>> GetNewestAsync(int page, int pageSize, string? search, CancellationToken ct);
}
