using Dapper;
using Microsoft.Data.SqlClient;

namespace Sql2Mcp.Core;

internal sealed class SqlServerDatabase(string connectionString) : IGateDatabase
{
    // Unter dieser Nummer meldet der SqlClient ein überschrittenes Zeitlimit.
    private const int TimeoutErrorNumber = -2;

    // INFORMATION_SCHEMA zeigt nur, worauf der angemeldete Benutzer Rechte hat. Genau das wollen wir:
    // Eine Tabelle, die er nicht lesen darf, soll bei der Prüfung auch als fehlend auffallen.
    private const string SchemaSql =
        "SELECT TABLE_SCHEMA AS [Schema], TABLE_NAME AS [Table], COLUMN_NAME AS [Column], DATA_TYPE AS [DataType] " +
        "FROM INFORMATION_SCHEMA.COLUMNS";

    public async Task<List<T>> QueryAsync<T>(
        string sql,
        IReadOnlyDictionary<string, object?> parameters,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var arguments = new DynamicParameters();

        foreach (var (name, value) in parameters)
        {
            arguments.Add(name, value);
        }

        var command = new CommandDefinition(sql, arguments, commandTimeout: timeoutSeconds, cancellationToken: cancellationToken);

        try
        {
            // Jede Abfrage bekommt ihre eigene Verbindung. Das Pooling im SqlClient macht das billig,
            // und wir müssen uns nicht um Verbindungen kümmern, die zwischen zwei Abfragen abgerissen sind.
            await using var connection = new SqlConnection(connectionString);
            var rows = await connection.QueryAsync<T>(command).ConfigureAwait(false);

            return rows.AsList();
        }
        catch (SqlException ex) when (ex.Number == TimeoutErrorNumber)
        {
            throw new TimeoutException($"The query did not finish within {timeoutSeconds} seconds.", ex);
        }
    }

    public async Task<IReadOnlyList<SchemaColumn>> ReadSchemaAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        var columns = await connection
            .QueryAsync<SchemaColumn>(new CommandDefinition(SchemaSql, cancellationToken: cancellationToken))
            .ConfigureAwait(false);

        return columns.AsList();
    }
}
