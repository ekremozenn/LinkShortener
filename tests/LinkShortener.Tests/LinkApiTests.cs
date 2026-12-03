using System.Net;
using System.Net.Http.Json;
using LinkShortener.Api.Links;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace LinkShortener.Tests;

public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
    private readonly SqliteConnection _keepAlive;

    public TestClock Clock { get; } = new();
    public int CreatePerMinute { get; init; } = 1000;

    public ApiFactory()
    {
        // A shared in-memory SQLite database lives as long as one connection is open.
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Links", _connectionString);
        builder.UseSetting("RateLimiting:CreatePerMinute", CreatePerMinute.ToString());
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }

    public HttpClient CreateNonRedirectingClient()
        => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keepAlive.Dispose();
    }
}

public sealed class LinkApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public LinkApiTests() => _client = _factory.CreateNonRedirectingClient();

    public void Dispose() => _factory.Dispose();

    private async Task<LinkResponse> CreateAsync(CreateLinkRequest request)
    {
        var response = await _client.PostAsJsonAsync("/api/links", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LinkResponse>())!;
    }

    [Fact]
    public async Task Creates_a_link_with_a_random_code()
    {
        var link = await CreateAsync(new("https://example.com/some/long/path?x=1"));

        Assert.Equal(7, link.Code.Length);
        Assert.Equal($"http://localhost/{link.Code}", link.ShortUrl);
        Assert.Equal("https://example.com/some/long/path?x=1", link.TargetUrl);
        Assert.Null(link.ExpiresAt);
    }

    [Fact]
    public async Task Short_code_redirects_and_counts_clicks()
    {
        var link = await CreateAsync(new("https://example.com", Alias: "my-link"));

        for (var i = 0; i < 3; i++)
        {
            var redirect = await _client.GetAsync("/my-link");
            Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
            Assert.Equal("https://example.com/", redirect.Headers.Location?.ToString());
        }

        var stats = await _client.GetFromJsonAsync<LinkResponse>($"/api/links/{link.Code}");
        Assert.Equal(3, stats!.Clicks);
        Assert.Equal(_factory.Clock.Now, stats.LastClickedAt);
    }

    [Fact]
    public async Task Duplicate_alias_returns_409()
    {
        await CreateAsync(new("https://example.com", Alias: "taken"));
        var response = await _client.PostAsJsonAsync("/api/links", new CreateLinkRequest("https://other.com", Alias: "taken"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Alias already taken", problem!.Title);
    }

    [Theory]
    [InlineData("not-a-url", null, null, "url")]
    [InlineData("ftp://example.com", null, null, "url")]
    [InlineData("javascript:alert(1)", null, null, "url")]
    [InlineData("https://example.com", "a", null, "alias")]
    [InlineData("https://example.com", "has space", null, "alias")]
    [InlineData("https://example.com", "api", null, "alias")]
    [InlineData("https://example.com", null, 0, "expiresInDays")]
    public async Task Invalid_requests_return_validation_problem(string url, string? alias, int? days, string field)
    {
        var response = await _client.PostAsJsonAsync("/api/links", new CreateLinkRequest(url, alias, days));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Contains(field, problem!.Errors.Keys);
    }

    [Fact]
    public async Task Expired_links_return_410()
    {
        await CreateAsync(new("https://example.com", Alias: "temp", ExpiresInDays: 7));

        _factory.Clock.Now = _factory.Clock.Now.AddDays(6);
        Assert.Equal(HttpStatusCode.Redirect, (await _client.GetAsync("/temp")).StatusCode);

        _factory.Clock.Now = _factory.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.Gone, (await _client.GetAsync("/temp")).StatusCode);
    }

    [Fact]
    public async Task Unknown_code_returns_404()
        => Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/nope123")).StatusCode);

    [Fact]
    public async Task Deleted_links_stop_working()
    {
        await CreateAsync(new("https://example.com", Alias: "bye"));

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync("/api/links/bye")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/bye")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync("/api/links/bye")).StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_healthy()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}

public sealed class RateLimitTests
{
    [Fact]
    public async Task Creating_too_many_links_returns_429()
    {
        using var factory = new ApiFactory { CreatePerMinute = 2 };
        var client = factory.CreateClient();

        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/links", new CreateLinkRequest("https://example.com"))).StatusCode);

        var limited = await client.PostAsJsonAsync("/api/links", new CreateLinkRequest("https://example.com"));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}
