using HackerNews.Api.Models;
using HackerNews.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HackerNews.Api.Controllers;

[ApiController]
[Route("api/stories")]
public sealed class StoriesController(IStoryService stories, ILogger<StoriesController> logger) : ControllerBase
{
    public const int MaxPageSize = 100;

    [HttpGet]
    public async Task<ActionResult<PagedResult<Story>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        if (page < 1)
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: "page must be 1 or greater.");
        if (pageSize is < 1 or > MaxPageSize)
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: $"pageSize must be between 1 and {MaxPageSize}.");

        try
        {
            return await stories.GetNewestAsync(page, pageSize, search, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Hacker News API request failed");
            return Problem(statusCode: StatusCodes.Status502BadGateway, detail: "Hacker News is currently unavailable.");
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Hacker News API request timed out");
            return Problem(statusCode: StatusCodes.Status502BadGateway, detail: "Hacker News is currently unavailable.");
        }
        catch (System.Text.Json.JsonException ex)
        {
            logger.LogError(ex, "Hacker News API returned invalid JSON");
            return Problem(statusCode: StatusCodes.Status502BadGateway, detail: "Hacker News is currently unavailable.");
        }
    }
}
