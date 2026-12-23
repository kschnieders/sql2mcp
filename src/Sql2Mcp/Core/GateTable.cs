using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Sql2Mcp.Core;

namespace Sql2Mcp;

/// <summary>
/// Base class for a gate. It defines which table and which columns can be read,
/// and offers the queries for them.
/// </summary>
/// <typeparam name="T">The class a row is read into.</typeparam>
/// <remarks>
/// Gates are registered with <c>AddSql2Mcp(...).AddGate&lt;T&gt;()</c> and then injected like any other service.
/// A gate created by hand with <c>new</c> has no database and cannot run queries.
/// </remarks>
/// <example>
/// <code>
/// public class CustomerGate : GateTable&lt;Customer&gt;
/// {
///     protected override void Configure(TableBuilder&lt;Customer&gt; table)
///     {
///         table.FromTable("Customers");
///         table.Allow(c => c.Id, c => c.Name, c => c.City);
///     }
///
///     [GateQuery("Finds customers in a given city.")]
///     public Task&lt;List&lt;Customer&gt;&gt; ByCityAsync(string city)
///         => QueryAsync("City = @city", new { city });
/// }
/// </code>
/// </example>
public abstract class GateTable<T> : IGate
    where T : class
{
    private GateRuntime? _runtime;

    /// <summary>
    /// Describes the gate. This method runs exactly once per gate type, when the application starts.
    /// </summary>
    /// <param name="table">The builder for table, columns and limits.</param>
    protected abstract void Configure(TableBuilder<T> table);

    /// <summary>
    /// Default query: returns rows of the table, optionally filtered and sorted.
    /// </summary>
    /// <param name="filter">Conditions, sort order and row count. Without it you get the first rows up to the limit.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <exception cref="GateFilterException">The filter uses a column that is not allowed.</exception>
    /// <exception cref="GateQueryException">The query failed at the database or took too long.</exception>
    public Task<List<T>> ListAsync(GateFilter? filter = null, CancellationToken cancellationToken = default)
    {
        var (runtime, gate) = Resolve();
        return runtime.RunAsync<T>(gate, DefaultQueries.List, QueryBuilder.List(gate, filter), cancellationToken);
    }

    /// <summary>
    /// Default query: returns the row with the given key, or <see langword="null"/>.
    /// </summary>
    /// <param name="id">The value of the key column.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <exception cref="InvalidOperationException">The gate has no key column.</exception>
    /// <exception cref="GateQueryException">The query failed at the database or took too long.</exception>
    public async Task<T?> GetByIdAsync(object id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        var (runtime, gate) = Resolve();
        var rows = await runtime
            .RunAsync<T>(gate, DefaultQueries.ById, QueryBuilder.ById(gate, id), cancellationToken)
            .ConfigureAwait(false);

        return rows.FirstOrDefault();
    }

    /// <summary>
    /// Runs a custom query. Columns, table and row limit still come from the gate.
    /// Only the condition after <c>WHERE</c> is given here.
    /// </summary>
    /// <param name="condition">
    /// The condition as fixed SQL text, for example <c>"City = @city"</c>.
    /// Values never belong in this text. They always go into <paramref name="parameters"/>.
    /// </param>
    /// <param name="parameters">The values for the placeholders, most easily as <c>new { city }</c>.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <param name="queryName">Filled in by the compiler. Do not pass it yourself.</param>
    /// <exception cref="GateQueryException">The query failed at the database or took too long.</exception>
    protected Task<List<T>> QueryAsync(
        // [ConstantExpected] lässt den Compiler warnen, sobald hier etwas Zusammengebautes ankommt,
        // etwa $"City = '{city}'". Genau so entsteht SQL-Injection, und so fällt es schon beim Bauen auf.
        [ConstantExpected] string condition,
        object? parameters = null,
        CancellationToken cancellationToken = default,
        [CallerMemberName] string queryName = "")
    {
        var (runtime, gate) = Resolve();

        // Im Log soll derselbe Name stehen, den auch das MCP-Tool trägt.
        var name = gate.Queries.FirstOrDefault(q => q.Method.Name == queryName)?.Name ?? NameConverter.ToQueryName(queryName);
        var query = QueryBuilder.Custom(gate, condition, ParameterReader.Read(parameters));

        return runtime.RunAsync<T>(gate, name, query, cancellationToken);
    }

    void IGate.Attach(GateRuntime runtime) => _runtime = runtime;

    GateDefinition IGate.BuildDefinition(Sql2McpOptions options)
    {
        var builder = new TableBuilder<T>();

        try
        {
            Configure(builder);
        }
        catch (Exception ex)
        {
            // Auch ein Fehler mitten im Configure soll in der Sammelmeldung beim Start landen,
            // zusammen mit den Problemen der anderen Gates.
            builder.Settings.Problems.Add(($"Configure failed with {ex.GetType().Name}: {ex.Message}", null));
        }

        return GateDefinitionFactory.Create(GetType(), typeof(T), builder.Settings, options);
    }

    async Task<IReadOnlyList<object>> IGate.ListRowsAsync(GateFilter? filter, CancellationToken cancellationToken) =>
        await ListAsync(filter, cancellationToken).ConfigureAwait(false);

    async Task<object?> IGate.GetRowByIdAsync(object id, CancellationToken cancellationToken) =>
        await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);

    private (GateRuntime Runtime, GateDefinition Gate) Resolve()
    {
        var runtime = _runtime ?? throw new InvalidOperationException(
            $"{GetType().Name} is not connected to a database. Register it with AddSql2Mcp(...).AddGate<{GetType().Name}>() " +
            "and let dependency injection create it instead of calling the constructor yourself.");

        return (runtime, runtime.DefinitionOf(this));
    }
}
