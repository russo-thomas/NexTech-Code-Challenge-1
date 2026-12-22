using HackerNews.Api.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IValidateOptions<HackerNewsOptions>, HackerNewsOptionsValidator>();
builder.Services.AddOptions<HackerNewsOptions>()
    .Bind(builder.Configuration.GetSection(HackerNewsOptions.SectionName))
    .ValidateOnStart();

builder.Services.AddControllers();
builder.Services.AddMemoryCache();

// Named client via IHttpClientFactory so the singleton services below never hold a stale handler.
builder.Services.AddHttpClient(HackerNewsClient.HttpClientName, (sp, http) =>
{
    var options = sp.GetRequiredService<IOptions<HackerNewsOptions>>().Value;
    http.BaseAddress = new Uri(options.BaseUrl);
    http.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddSingleton<IHackerNewsClient, HackerNewsClient>();
builder.Services.AddSingleton<IStoryService, StoryService>(); // singleton: owns the cache-load lock

var app = builder.Build();

// The Angular build is copied into wwwroot for single-app deployment (see README).
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { } // exposed for WebApplicationFactory in integration tests
