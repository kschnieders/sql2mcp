using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Sql2Mcp.Mcp;

namespace Sql2Mcp;

/// <summary>
/// The MCP endpoint created by <c>MapSql2Mcp</c>. Use it to decide who may call the endpoint.
/// </summary>
/// <remarks>
/// The usual ASP.NET Core methods <c>RequireAuthorization()</c> and <c>AllowAnonymous()</c> work on it as well.
/// </remarks>
public sealed class Sql2McpEndpointBuilder : IEndpointConventionBuilder
{
    private readonly IEndpointConventionBuilder _inner;

    internal Sql2McpEndpointBuilder(IEndpointConventionBuilder inner)
    {
        _inner = inner;
    }

    /// <summary>
    /// Protects the endpoint with one or more API keys. A caller must send one of them,
    /// either as <c>Authorization: Bearer &lt;key&gt;</c> or as <c>X-API-Key: &lt;key&gt;</c>.
    /// </summary>
    /// <param name="apiKeys">
    /// The accepted keys, each at least 16 characters long. Pass several to give every client its own key,
    /// or to switch to a new key without downtime.
    /// </param>
    /// <exception cref="ArgumentException">No key was given, or a key is empty or too short.</exception>
    /// <example>
    /// <code>
    /// app.MapSql2Mcp("/mcp").RequireApiKey(builder.Configuration["Mcp:ApiKey"]);
    /// </code>
    /// </example>
    public Sql2McpEndpointBuilder RequireApiKey(params string?[] apiKeys)
    {
        var filter = new ApiKeyFilter(ApiKeyFilter.Validate(apiKeys));

        this.AddEndpointFilter(filter);
        this.WithMetadata(new ApiKeyMetadata());

        return this;
    }

    /// <inheritdoc />
    public void Add(Action<EndpointBuilder> convention) => _inner.Add(convention);

    /// <inheritdoc />
    public void Finally(Action<EndpointBuilder> finallyConvention) => _inner.Finally(finallyConvention);
}
