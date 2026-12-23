namespace Sql2Mcp.Core;

/// <summary>
/// The only place that really talks to the database.
/// An interface, so that the unit tests do not need SQL Server.
/// </summary>
internal interface IGateDatabase
{
    /// <exception cref="TimeoutException">The query exceeded the timeout.</exception>
    Task<List<T>> QueryAsync<T>(
        string sql,
        IReadOnlyDictionary<string, object?> parameters,
        int timeoutSeconds,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SchemaColumn>> ReadSchemaAsync(CancellationToken cancellationToken);
}

/// <summary>A column as it really exists in the database.</summary>
internal sealed class SchemaColumn
{
    public string Schema { get; init; } = string.Empty;

    public string Table { get; init; } = string.Empty;

    public string Column { get; init; } = string.Empty;

    public string DataType { get; init; } = string.Empty;
}
