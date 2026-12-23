using System.Reflection;

namespace Sql2Mcp.Core;

/// <summary>
/// The fully evaluated configuration of a gate. Built once per gate type and only read after that.
/// </summary>
internal sealed class GateDefinition
{
    /// <summary>The type the gate is registered as.</summary>
    public required Type GateType { get; init; }

    public required Type RowType { get; init; }

    /// <summary>Name for error messages, the way the developer sees it in the code.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Name in lower case with underscores. Shows up in logs and tool names.</summary>
    public required string Name { get; init; }

    // Schema, Tabelle und Spaltennamen sind änderbar, weil die Startprüfung hier die exakte
    // Schreibweise aus der Datenbank einträgt (siehe SchemaValidator).
    public required string Schema { get; set; }

    public required string Table { get; set; }

    public string? Description { get; init; }

    public required IReadOnlyList<GateColumn> Columns { get; init; }

    public GateColumn? Key { get; init; }

    public required int MaxRows { get; init; }

    public required int TimeoutSeconds { get; init; }

    public required IReadOnlyList<GateQueryDefinition> Queries { get; init; }

    /// <summary>Rows are built through a constructor (typical for records) instead of setters.</summary>
    public required bool UsesConstructor { get; init; }

    public required IReadOnlyList<GateProblem> Problems { get; init; }

    /// <summary>Allowed columns whose name sounds sensitive and that were not confirmed.</summary>
    public required IReadOnlyList<GateColumn> UnconfirmedSensitiveColumns { get; init; }

    public GateColumn? FindColumn(string name) =>
        Columns.FirstOrDefault(c => string.Equals(c.PropertyName, name, StringComparison.OrdinalIgnoreCase))
        ?? Columns.FirstOrDefault(c => string.Equals(c.ColumnName, name, StringComparison.OrdinalIgnoreCase));

    public string QualifiedName(string queryName) => $"{Name}_{queryName}";

    public IEnumerable<string> QueryNames()
    {
        yield return DefaultQueries.List;

        if (Key is not null)
        {
            yield return DefaultQueries.ById;
        }

        foreach (var query in Queries)
        {
            yield return query.Name;
        }
    }
}

internal sealed class GateColumn(PropertyInfo property, string columnName, string? description)
{
    public PropertyInfo Property { get; } = property;

    public string PropertyName => Property.Name;

    public string ColumnName { get; set; } = columnName;

    public string? Description { get; } = description;

    /// <summary>The type without the <c>?</c> of <see cref="Nullable{T}"/>.</summary>
    public Type ValueType { get; } = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
}

internal sealed class GateQueryDefinition
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    public required MethodInfo Method { get; init; }

    /// <summary>All parameters of the method, including a <see cref="CancellationToken"/> if there is one.</summary>
    public required IReadOnlyList<ParameterInfo> Parameters { get; init; }
}

internal static class DefaultQueries
{
    public const string List = "list";
    public const string ById = "by_id";
}
