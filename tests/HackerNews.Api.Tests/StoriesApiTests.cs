using System.Net;
using System.Net.Http.Json;
using HackerNews.Api.Models;
using HackerNews.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HackerNews.Api.Tests;

/// <summary>End-to-end through the real pipeline (routing, DI, JSON), with only Hacker News faked.</summary>
public class StoriesApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _http;

    public StoriesApiTests(WebApplicationFactory<Program> factory)
    {
        var fake = new FakeHackerNewsClient()
            .AddStory(3, title: "Angular 21 released")
            .AddStory(2, title: "Ask HN: favourite editor?", url: null)
            .AddStory(1, title: "C# tips");

        _http = factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
        {
            services.RemoveAll<IHackerNewsClient>();
            services.AddSingleton<IHackerNewsClient>(fake);
        })).CreateClient();
    }

    [Fact]
    public async Task Get_returns_paged_stories()
    {
        var result = await _http.GetFromJsonAsync<PagedResult<Story>>("/api/stories?page=1&pageSize=2");

        Assert.NotNull(result);
        Assert.Equal([3, 2], result.Items.Select(s => s.Id));
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(2, result.TotalPages);
    }

    [Fact]
    public async Task Get_includes_stories_without_urls()
    {
        var result = await _http.GetFromJsonAsync<PagedResult<Story>>("/api/stories");

        Assert.Contains(result!.Items, s => s.Id == 2 && s.Url is null);
    }

    [Fact]
    public async Task Get_filters_by_search_term()
    {
        var result = await _http.GetFromJsonAsync<PagedResult<Story>>("/api/stories?search=c%23");

        Assert.Equal([1], result!.Items.Select(s => s.Id));
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task Get_rejects_invalid_paging_parameters(string query)
    {
        var response = await _http.GetAsync($"/api/stories?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
