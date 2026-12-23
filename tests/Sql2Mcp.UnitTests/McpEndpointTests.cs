using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class McpEndpointTests
{
    private const string Production = "Production";

    [Fact]
    public async Task WithoutAddMcp_NoEndpointIsAvailable()
    {
        await using var app = await McpTestApp.StartAsync(addMcp: false, map: _ => { });

        var response = await PostJsonAsync(app, "/mcp");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task WithAddMcpButWithoutMapSql2Mcp_NoEndpointIsAvailable()
    {
        await using var app = await McpTestApp.StartAsync(map: _ => { });

        var response = await PostJsonAsync(app, "/mcp");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MapSql2Mcp_WithoutAddMcp_ExplainsWhatIsMissing()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            McpTestApp.StartAsync(addMcp: false, map: app => app.MapSql2Mcp("/mcp")));

        Assert.Contains("AddMcp()", error.Message);
    }

    [Fact]
    public async Task OutsideDevelopment_EndpointWithoutAuthorization_StopsStartup()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => McpTestApp.StartAsync(Production));

        Assert.Contains("has no authorization", error.Message);
    }

    [Fact]
    public async Task InDevelopment_EndpointWithoutAuthorization_Starts()
    {
        await using var app = await McpTestApp.StartAsync("Development");
        await using var client = await app.ConnectAsync();

        Assert.NotEmpty(await client.ListToolsAsync());
    }

    [Fact]
    public async Task OutsideDevelopment_EndpointWithAllowAnonymous_Starts()
    {
        await using var app = await McpTestApp.StartAsync(Production, map: a => a.MapSql2Mcp("/mcp").AllowAnonymous());
        await using var client = await app.ConnectAsync();

        Assert.NotEmpty(await client.ListToolsAsync());
    }

    [Fact]
    public async Task OutsideDevelopment_EndpointWithAuthorization_StartsAndRejectsAnonymousCalls()
    {
        await using var app = await McpTestApp.StartAsync(
            Production,
            services: AddBearerAuthentication,
            map: a => a.MapSql2Mcp("/mcp").RequireAuthorization());

        var response = await PostJsonAsync(app, "/mcp");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task OutsideDevelopment_AuthorizationOnTheRouteGroup_Counts()
    {
        await using var app = await McpTestApp.StartAsync(
            Production,
            services: AddBearerAuthentication,
            map: a => a.MapGroup("/ai").RequireAuthorization().MapSql2Mcp("/mcp"));

        var response = await PostJsonAsync(app, "/ai/mcp");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task OutsideDevelopment_FallbackPolicy_Counts()
    {
        await using var app = await McpTestApp.StartAsync(Production, services: services =>
        {
            services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
            services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        });

        var response = await PostJsonAsync(app, "/mcp");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // Mit dem richtigen Content-Type, sonst antwortet schon das Routing mit 415,
    // und die Anfrage kommt gar nicht erst bis zur Anmeldung.
    private static Task<HttpResponseMessage> PostJsonAsync(McpTestApp app, string path) =>
        app.Http.PostAsync(path, new StringContent("{}", Encoding.UTF8, "application/json"));

    private static void AddBearerAuthentication(IServiceCollection services)
    {
        services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
        services.AddAuthorization();
    }
}
