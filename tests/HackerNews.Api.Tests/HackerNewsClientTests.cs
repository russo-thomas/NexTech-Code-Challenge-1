using System.Net;
using System.Text;
using System.Text.Json;
using HackerNews.Api.Services;

namespace HackerNews.Api.Tests;

public class HackerNewsClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, string> respond) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(respond(request), Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri("https://hn.test/v0/") };
    }

    [Fact]
    public async Task GetNewStoryIdsAsync_parses_id_array()
    {
        var handler = new StubHandler(_ => "[3,2,1]");
        var sut = new HackerNewsClient(new StubFactory(handler));

        var ids = await sut.GetNewStoryIdsAsync(default);

        Assert.Equal([3, 2, 1], ids);
        Assert.Equal("https://hn.test/v0/newstories.json", Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task GetNewStoryIdsAsync_rejects_null_payload()
    {
        var sut = new HackerNewsClient(new StubFactory(new StubHandler(_ => "null")));

        await Assert.ThrowsAsync<JsonException>(() => sut.GetNewStoryIdsAsync(default));
    }

    [Fact]
    public async Task GetItemAsync_maps_hacker_news_fields()
    {
        var handler = new StubHandler(_ =>
            """{"id":42,"type":"story","title":"Hello","url":"https://a.test","by":"bob","time":1700000000,"score":5}""");
        var sut = new HackerNewsClient(new StubFactory(handler));

        var item = await sut.GetItemAsync(42, default);

        Assert.NotNull(item);
        Assert.Equal(42, item.Id);
        Assert.Equal("Hello", item.Title);
        Assert.Equal("https://a.test", item.Url);
        Assert.Equal("bob", item.By);
        Assert.False(item.Deleted);
        Assert.Equal("https://hn.test/v0/item/42.json", Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task GetItemAsync_returns_null_when_hacker_news_returns_null()
    {
        var sut = new HackerNewsClient(new StubFactory(new StubHandler(_ => "null")));

        Assert.Null(await sut.GetItemAsync(1, default));
    }
}
