using System.Text;

namespace Sql2Mcp.Core;

/// <summary>A finished query: SQL text, parameters and the row limit that applies to it.</summary>
internal sealed class BuiltQuery
{
    public required string Sql { get; init; }

    public required Dictionary<string, object?> Parameters { get; init; }

    /// <summary>Parameters with readable names for the log (the column name instead of <c>sql2mcp_p0</c>).</summary>
    public required IReadOnlyList<KeyValuePair<string, object?>> LoggedParameters { get; init; }

    public required int Limit { get; init; }
}

/// <summary>
/// Builds the SQL for all queries. The rule behind it is simple: names only come from the
/// gate definition and are quoted, values only go in as parameters.
/// </summary>
internal static class QueryBuilder
{
    // Eigener Präfix für unsere Parameter, damit sie sich nicht mit denen aus QueryAsync beißen.
    public const string ReservedPrefix = "sql2mcp_";

    private const string TopParameter = ReservedPrefix + "top";

    public static BuiltQuery List(GateDefinition gate, GateFilter? filter)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        var logged = new List<KeyValuePair<string, object?>>();
        var conditions = new List<string>();

        foreach (var condition in filter?.Conditions ?? [])
        {
            var column = RequireColumn(gate, condition.Column, "filter");
            conditions.Add(BuildCondition(column, condition, parameters, logged));
        }

        var orderBy = filter?.OrderColumn is { } orderColumn ? RequireColumn(gate, orderColumn, "sort") : gate.Key;

        // Das Limit des Gates ist die Obergrenze. Take() darf es nur kleiner machen.
        var limit = Math.Min(filter?.Limit ?? gate.MaxRows, gate.MaxRows);
        var where = conditions.Count == 0 ? null : string.Join(" AND ", conditions);

        return Assemble(gate, where, orderBy, filter?.Descending ?? false, limit, parameters, logged);
    }

    public static BuiltQuery ById(GateDefinition gate, object id)
    {
        var key = gate.Key ?? throw new InvalidOperationException(
            $"Gate '{gate.DisplayName}' has no key column. Call table.Key(...) in Configure to enable lookups by ID.");

        if (!ValueConverter.TryConvert(id, key.Property.PropertyType, out var value))
        {
            throw new GateFilterException($"The ID must be {ValueConverter.Describe(key.Property.PropertyType)}.");
        }

        const string name = ReservedPrefix + "id";
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { [name] = value };
        var logged = new List<KeyValuePair<string, object?>> { new(key.PropertyName, value) };

        return Assemble(gate, $"{Quote(key.ColumnName)} = @{name}", orderBy: null, descending: false, limit: 1, parameters, logged);
    }

    public static BuiltQuery Custom(GateDefinition gate, string condition, IReadOnlyDictionary<string, object?> userParameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(condition);

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var (name, value) in userParameters)
        {
            if (name.StartsWith(ReservedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Parameter names starting with '{ReservedPrefix}' are reserved. Rename '{name}'.", nameof(userParameters));
            }

            parameters[name] = value;
        }

        // Die Klammern sorgen dafür, dass ein OR in der Bedingung nichts aushebelt,
        // was wir selbst noch mit AND anhängen (heute nichts, später die festen Filter).
        return Assemble(gate, $"({condition})", gate.Key, descending: false, gate.MaxRows, parameters, [.. userParameters]);
    }

    /// <summary>
    /// Puts a name in square brackets. A closing bracket inside the name is doubled,
    /// so even a table name like <c>Weird]Name</c> cannot break out of the quoting.
    /// </summary>
    public static string Quote(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static BuiltQuery Assemble(
        GateDefinition gate,
        string? where,
        GateColumn? orderBy,
        bool descending,
        int limit,
        Dictionary<string, object?> parameters,
        IReadOnlyList<KeyValuePair<string, object?>> logged)
    {
        parameters[TopParameter] = limit;

        var sql = new StringBuilder("SELECT TOP (@").Append(TopParameter).Append(") ");
        sql.AppendJoin(", ", gate.Columns.Select(SelectColumn));
        sql.Append(" FROM ").Append(Quote(gate.Schema)).Append('.').Append(Quote(gate.Table));

        if (where is not null)
        {
            sql.Append(" WHERE ").Append(where);
        }

        // TOP ohne ORDER BY liefert, was der Server gerade für richtig hält. Mit Sortierung
        // kommt bei gleicher Abfrage auch zweimal dasselbe heraus.
        if (orderBy is not null)
        {
            sql.Append(" ORDER BY ").Append(Quote(orderBy.ColumnName)).Append(descending ? " DESC" : string.Empty);
        }

        return new BuiltQuery { Sql = sql.ToString(), Parameters = parameters, LoggedParameters = logged, Limit = limit };
    }

    // Der Alias sorgt dafür, dass Dapper die Spalte der richtigen Property zuordnet, auch wenn sie in der Datenbank anders heißt.
    private static string SelectColumn(GateColumn column) =>
        column.ColumnName == column.PropertyName
            ? Quote(column.ColumnName)
            : $"{Quote(column.ColumnName)} AS {Quote(column.PropertyName)}";

    private static GateColumn RequireColumn(GateDefinition gate, string name, string purpose) =>
        gate.FindColumn(name) ?? throw new GateFilterException(
            $"Column '{name}' cannot be used to {purpose}. Allowed columns: {string.Join(", ", gate.Columns.Select(c => c.PropertyName))}.");

    private static string BuildCondition(
        GateColumn column,
        FilterCondition condition,
        Dictionary<string, object?> parameters,
        List<KeyValuePair<string, object?>> logged)
    {
        var quoted = Quote(column.ColumnName);

        if (condition.Value is null)
        {
            // "= NULL" trifft in SQL nie zu, deshalb braucht null die eigene Schreibweise.
            return condition.Operator switch
            {
                FilterOperator.Equal => $"{quoted} IS NULL",
                FilterOperator.NotEqual => $"{quoted} IS NOT NULL",
                _ => throw new GateFilterException($"Column '{column.PropertyName}' can only be compared to null with Equal or NotEqual."),
            };
        }

        if (!ValueConverter.TryConvert(condition.Value, column.Property.PropertyType, out var value))
        {
            throw new GateFilterException(
                $"The value for column '{column.PropertyName}' must be {ValueConverter.Describe(column.Property.PropertyType)}.");
        }

        var name = ReservedPrefix + "p" + parameters.Count;
        logged.Add(new(column.PropertyName, value));

        var comparison = condition.Operator switch
        {
            FilterOperator.Equal => "=",
            FilterOperator.NotEqual => "<>",
            FilterOperator.GreaterThan => ">",
            FilterOperator.GreaterThanOrEqual => ">=",
            FilterOperator.LessThan => "<",
            FilterOperator.LessThanOrEqual => "<=",
            _ => null,
        };

        if (comparison is not null)
        {
            parameters[name] = value;
            return $"{quoted} {comparison} @{name}";
        }

        if (value is not string text)
        {
            throw new GateFilterException($"{condition.Operator} only works on text columns, and '{column.PropertyName}' is not one.");
        }

        var escaped = EscapeLike(text);

        parameters[name] = condition.Operator switch
        {
            FilterOperator.Contains => $"%{escaped}%",
            FilterOperator.StartsWith => $"{escaped}%",
            FilterOperator.EndsWith => $"%{escaped}",
            _ => throw new GateFilterException($"Operator '{condition.Operator}' is not supported."),
        };

        return $@"{quoted} LIKE @{name} ESCAPE '\'";
    }

    // Wer nach "50%" sucht, meint das Prozentzeichen und keinen Platzhalter.
    // Ohne Escaping würde LIKE daraus "alles, was mit 50 anfängt" machen.
    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal)
            .Replace("[", @"\[", StringComparison.Ordinal);
}
