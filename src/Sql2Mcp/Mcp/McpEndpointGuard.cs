using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Sql2Mcp.Mcp;

/// <summary>Shows that <c>AddMcp()</c> was called.</summary>
internal sealed class McpMarker;

/// <summary>Marks the endpoints created by <c>MapSql2Mcp</c>.</summary>
internal sealed class Sql2McpEndpointMetadata;

/// <summary>
/// Keeps the MCP endpoint from going online unprotected by accident.
/// </summary>
/// <remarks>
/// A startup filter, because this is the one place where all endpoints and their settings
/// are already final but the server does not accept requests yet. A hosted service would run too early.
/// </remarks>
internal sealed class McpEndpointGuard(IHostEnvironment environment, IOptions<AuthorizationOptions> authorization) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);

        // Beim Entwickeln soll man den Endpunkt ohne Anmeldung ausprobieren können.
        if (environment.IsDevelopment())
        {
            return;
        }

        // Eine Fallback-Policy schützt jeden Endpunkt, der selbst nichts festlegt. Dann ist auch unserer geschützt.
        if (authorization.Value.FallbackPolicy is not null)
        {
            return;
        }

        var endpoints = app.ApplicationServices.GetService<EndpointDataSource>()?.Endpoints ?? [];

        var unprotected = endpoints.Any(endpoint =>
            endpoint.Metadata.GetMetadata<Sql2McpEndpointMetadata>() is not null && !HasDecision(endpoint));

        if (unprotected)
        {
            throw new InvalidOperationException(
                "The sql2mcp MCP endpoint has no authorization. Outside development, add RequireApiKey(...) or " +
                "RequireAuthorization() to MapSql2Mcp(...), or AllowAnonymous() if the endpoint is really meant to be open to everyone.");
        }
    };

    // Ob angemeldet oder bewusst offen, ist uns gleich. Hauptsache, jemand hat es entschieden.
    private static bool HasDecision(Endpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
        || endpoint.Metadata.GetMetadata<AuthorizationPolicy>() is not null
        || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
        || endpoint.Metadata.GetMetadata<ApiKeyMetadata>() is not null;
}
