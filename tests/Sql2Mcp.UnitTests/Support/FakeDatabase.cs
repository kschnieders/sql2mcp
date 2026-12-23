using Sql2Mcp.Core;

namespace Sql2Mcp.UnitTests.Support;

/// <summary>
/// Takes the place of SQL Server in the unit tests. Remembers what was queried
/// and returns the rows the test put in beforehand.
/// </summary>
internal sealed class FakeDatabase : IGateDatabase
{
    public const string ConnectionString = "Server=not-used";

    public List<ExecutedQuery> Queries { get; } = [];

    public List<object> Rows { get; } = [];

    public List<SchemaColumn> Schema { get; } = [];

    public Exception? Failure { get; set; }

    public int SchemaReads { get; private set; }

    public ExecutedQuery LastQuery => Queries[^1];

    /// <summary>A database that matches the gates from <c>Models.cs</c>.</summary>
    public static FakeDatabase WithSampleSchema() => new FakeDatabase()
        .AddTable("Customers", ("Id", "int"), ("Name", "nvarchar"), ("City", "nvarchar"), ("Email", "nvarchar"))
        .AddTable("Products", ("Id", "int"), ("Name", "nvarchar"), ("Price", "decimal"));

    public FakeDatabase AddTable(string table, params (string Name, string Type)[] columns) => AddTable("dbo", table, columns);

    public FakeDatabase AddTable(string schema, string table, params (string Name, string Type)[] columns)
    {
        Schema.AddRange(columns.Select(c => new SchemaColumn { Schema = schema, Table = table, Column = c.Name, DataType = c.Type }));
        return this;
    }

    public Task<List<T>> QueryAsync<T>(
        string sql,
        IReadOnlyDictionary<string, object?> parameters,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Queries.Add(new ExecutedQuery(sql, parameters, timeoutSeconds));

        return Failure is null ? Task.FromResult(Rows.Cast<T>().ToList()) : Task.FromException<List<T>>(Failure);
    }

    public Task<IReadOnlyList<SchemaColumn>> ReadSchemaAsync(CancellationToken cancellationToken)
    {
        SchemaReads++;
        return Failure is null ? Task.FromResult<IReadOnlyList<SchemaColumn>>(Schema) : Task.FromException<IReadOnlyList<SchemaColumn>>(Failure);
    }
}

internal sealed record ExecutedQuery(string Sql, IReadOnlyDictionary<string, object?> Parameters, int TimeoutSeconds);
