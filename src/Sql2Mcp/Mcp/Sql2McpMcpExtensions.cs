using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using Sql2Mcp.Mcp;

namespace Sql2Mcp;

/// <summary>Switches on the MCP endpoint that AI assistants use to call the gates as tools.</summary>
public static class Sql2McpMcpExtensions
{
    /// <summary>
    /// Prepares MCP. Nothing is reachable yet after this. For that you also need
    /// <see cref="MapSql2Mcp"/>.
    /// </summary>
    /// <param name="builder">The builder returned by <c>AddSql2Mcp</c>.</param>
    public static Sql2McpBuilder AddMcp(this Sql2McpBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;

        if (services.Any(descriptor => descriptor.ServiceType == typeof(McpMarker)))
        {
            return builder;
        }

        services.AddSingleton<McpMarker>();
        services.AddMcpServer().WithHttpTransport();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<McpServerOptions>, GateToolsSetup>());
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, McpEndpointGuard>());

        return builder;
    }

    /// <summary>
    /// Makes the MCP endpoint available under the given path.
    /// </summary>
    /// <param name="endpoints">The application or a route group.</param>
    /// <param name="pattern">The path of the endpoint.</param>
    /// <returns>
    /// The endpoint, so that you can add <c>RequireApiKey(...)</c>, <c>RequireAuthorization()</c> or <c>AllowAnonymous()</c>.
    /// Outside development, the application only starts if one of them is set.
    /// </returns>
    /// <exception cref="InvalidOperationException"><see cref="AddMcp"/> was not called.</exception>
    public static Sql2McpEndpointBuilder MapSql2Mcp(this IEndpointRouteBuilder endpoints, string pattern = "/mcp")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        // Stillschweigend nichts zu tun wäre hier die schlechtere Wahl: Der Endpunkt wäre einfach
        // nicht da, und man sucht den Grund dann an der falschen Stelle.
        if (endpoints.ServiceProvider.GetService<McpMarker>() is null)
        {
            throw new InvalidOperationException(
                "MapSql2Mcp needs MCP to be switched on. Add .AddMcp() to the AddSql2Mcp(...) call.");
        }

        return new Sql2McpEndpointBuilder(endpoints.MapMcp(pattern).WithMetadata(new Sql2McpEndpointMetadata()));
    }
}
