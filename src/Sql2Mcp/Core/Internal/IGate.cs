namespace Sql2Mcp.Core;

/// <summary>
/// A gate seen without its row type. Registration, startup validation and MCP work with this,
/// because they have to handle all gates and do not know <c>T</c>.
/// </summary>
internal interface IGate
{
    void Attach(GateRuntime runtime);

    GateDefinition BuildDefinition(Sql2McpOptions options);

    Task<IReadOnlyList<object>> ListRowsAsync(GateFilter? filter, CancellationToken cancellationToken);

    Task<object?> GetRowByIdAsync(object id, CancellationToken cancellationToken);
}
