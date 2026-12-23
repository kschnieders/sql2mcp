using System.Net;
using System.Text;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class McpApiKeyTests
{
    private const string Key = "test-key-0123456789abcdef";
    private const string SecondKey = "another-key-fedcba9876543210";

    private static Task<McpTestApp> StartAsync(params string?[] keys) =>
        McpTestApp.StartAsync("Production", map: app => app.MapSql2Mcp("/mcp").RequireApiKey(keys));

    [Fact]
    public async Task OutsideDevelopment_EndpointWithApiKey_Starts()
    {
        await using var app = await StartAsync(Key);
        await using var client = await app.ConnectAsync(apiKey: Key);

        Assert.NotEmpty(await client.ListToolsAsync());
    }

    [Fact]
    public async Task Call_WithoutKey_IsRejected()
    {
        await using var app = await StartAsync(Key);

        var response = await PostAsync(app);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Empty(app.Database.Queries);
    }

    [Theory]
    [InlineData("Authorization", "Bearer wrong-key-0123456789abcdef")]
    [InlineData("Authorization", "Bearer ")]
    [InlineData("Authorization", "Basic dGVzdDp0ZXN0")]
    [InlineData("X-API-Key", "wrong-key-0123456789abcdef")]
    public async Task Call_WithWrongKey_IsRejected(string header, string value)
    {
        await using var app = await StartAsync(Key);

        var response = await PostAsync(app, header, value);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("Authorization", "Bearer " + Key)]
    [InlineData("Authorization", "bearer " + Key)]
    [InlineData("X-API-Key", Key)]
    public async Task Call_WithKey_GetsThrough(string header, string value)
    {
        await using var app = await StartAsync(Key);

        var response = await PostAsync(app, header, value);

        // Kein gültiger MCP-Aufruf, also meckert der MCP-Server. Entscheidend ist: Die Anmeldung ist durch.
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task EveryConfiguredKey_IsAccepted()
    {
        await using var app = await StartAsync(Key, SecondKey);

        await using var first = await app.ConnectAsync(apiKey: Key);
        await using var second = await app.ConnectAsync(apiKey: SecondKey);

        Assert.NotEmpty(await first.ListToolsAsync());
        Assert.NotEmpty(await second.ListToolsAsync());
    }

    [Fact]
    public async Task Tools_WorkThroughAProtectedEndpoint()
    {
        await using var app = await StartAsync(Key);
        await using var client = await app.ConnectAsync(apiKey: Key);

        var result = await client.CallToolAsync("customers_by_city", new Dictionary<string, object?> { ["city"] = "Berlin" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("Berlin", app.Database.LastQuery.Parameters["city"]);
    }

    [Fact]
    public async Task RejectedCall_IsLoggedWithoutTheKey()
    {
        await using var app = await StartAsync(Key);

        await PostAsync(app, "Authorization", "Bearer wrong-key-0123456789abcdef");

        Assert.Contains(app.Logs.Warnings, m => m.Contains("API key missing or wrong"));
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains("wrong-key") || m.Contains(Key));
    }

    [Fact]
    public async Task MissingConfigurationValue_StopsStartup()
    {
        // So sieht es aus, wenn der Schlüssel in der Konfiguration fehlt: Es kommt null an.
        var error = await Assert.ThrowsAsync<ArgumentException>(() => StartAsync((string?)null));

        Assert.Contains("Check that the configuration value is set", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short")]
    public async Task EmptyOrShortKey_StopsStartup(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => StartAsync(key));
    }

    [Fact]
    public async Task NoKeyAtAll_StopsStartup()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => StartAsync());
    }

    private static Task<HttpResponseMessage> PostAsync(McpTestApp app, string? header = null, string? value = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };

        if (header is not null)
        {
            request.Headers.TryAddWithoutValidation(header, value);
        }

        return app.Http.SendAsync(request);
    }
}
