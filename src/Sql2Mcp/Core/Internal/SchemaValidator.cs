using Dapper;

namespace Sql2Mcp.Core;

/// <summary>Compares a gate with what is really in the database.</summary>
internal static class SchemaValidator
{
    // Welcher .NET-Typ für welchen SQL-Typ aus dem SqlClient kommt.
    // Typen, die hier fehlen (xml, geography und so weiter), prüfen wir einfach nicht.
    private static readonly Dictionary<string, Type> ClrTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bigint"] = typeof(long),
        ["int"] = typeof(int),
        ["smallint"] = typeof(short),
        ["tinyint"] = typeof(byte),
        ["bit"] = typeof(bool),
        ["decimal"] = typeof(decimal),
        ["numeric"] = typeof(decimal),
        ["money"] = typeof(decimal),
        ["smallmoney"] = typeof(decimal),
        ["float"] = typeof(double),
        ["real"] = typeof(float),
        ["date"] = typeof(DateTime),
        ["datetime"] = typeof(DateTime),
        ["datetime2"] = typeof(DateTime),
        ["smalldatetime"] = typeof(DateTime),
        ["datetimeoffset"] = typeof(DateTimeOffset),
        ["time"] = typeof(TimeSpan),
        ["char"] = typeof(string),
        ["varchar"] = typeof(string),
        ["nchar"] = typeof(string),
        ["nvarchar"] = typeof(string),
        ["text"] = typeof(string),
        ["ntext"] = typeof(string),
        ["uniqueidentifier"] = typeof(Guid),
        ["binary"] = typeof(byte[]),
        ["varbinary"] = typeof(byte[]),
        ["image"] = typeof(byte[]),
        ["timestamp"] = typeof(byte[]),
    };

    public static List<GateProblem> Validate(GateDefinition gate, DatabaseSchema schema)
    {
        var problems = new List<GateProblem>();
        var table = schema.FindTable(gate.Schema, gate.Table);

        if (table is null)
        {
            problems.Add(new GateProblem(gate.DisplayName, $"table '{TableName(gate)}' does not exist.", TableHint(gate, schema)));
            return problems;
        }

        // Ab hier gilt die Schreibweise aus der Datenbank. In einer Datenbank, die Groß- und
        // Kleinschreibung unterscheidet, würde [customers] sonst die Prüfung bestehen und später scheitern.
        gate.Schema = table.Schema;
        gate.Table = table.Name;

        foreach (var column in gate.Columns)
        {
            var actual = table.FindColumn(column.ColumnName);

            if (actual is null)
            {
                var suggestion = NameSuggester.Suggest(column.ColumnName, table.Columns.Select(c => c.Column));

                problems.Add(new GateProblem(
                    gate.DisplayName,
                    $"column '{column.ColumnName}' does not exist in table '{table.Name}'.",
                    suggestion is null ? null : $"Did you mean '{suggestion}'?"));

                continue;
            }

            column.ColumnName = actual.Column;

            if (gate.UsesConstructor && ArrivesAsOtherType(column, actual) is { } arrivesAs)
            {
                problems.Add(new GateProblem(
                    gate.DisplayName,
                    $"column '{actual.Column}' is {actual.DataType} in the database and arrives as {arrivesAs.Name}, but the constructor parameter '{column.PropertyName}' is {column.ValueType.Name}.",
                    "Change the parameter type, or use a class with settable properties, which converts more freely."));
            }
        }

        return problems;
    }

    private static string TableName(GateDefinition gate) =>
        gate.Schema == TableSettings.DefaultSchema ? gate.Table : $"{gate.Schema}.{gate.Table}";

    private static string TableHint(GateDefinition gate, DatabaseSchema schema)
    {
        // Der Klassiker: "dbo.Customers" als ein Name. Gequotet sucht SQL Server dann nach einer
        // Tabelle, die wörtlich so heißt, und die gibt es natürlich nicht.
        var dot = gate.Table.IndexOf('.', StringComparison.Ordinal);

        if (dot > 0 && schema.FindTable(gate.Table[..dot], gate.Table[(dot + 1)..]) is { } split)
        {
            return $"Schema and table are separate arguments. Use FromTable(\"{split.Schema}\", \"{split.Name}\").";
        }

        var elsewhere = schema.Tables.FirstOrDefault(t => DatabaseSchema.Same(t.Name, gate.Table));

        if (elsewhere is not null)
        {
            return $"A table with this name exists in schema '{elsewhere.Schema}'. Use FromTable(\"{elsewhere.Schema}\", \"{elsewhere.Name}\").";
        }

        var candidates = schema.Tables.Where(t => DatabaseSchema.Same(t.Schema, gate.Schema)).Select(t => t.Name);
        var suggestion = NameSuggester.Suggest(gate.Table, candidates);

        return suggestion is null
            ? "Check the name, and that the database user is allowed to read the table."
            : $"Did you mean '{suggestion}'?";
    }

    /// <summary>
    /// For records, Dapper looks for the constructor whose parameter types match the returned columns exactly.
    /// If one does not match, the first query fails with a rather cryptic message.
    /// We would rather catch that at startup.
    /// </summary>
    private static Type? ArrivesAsOtherType(GateColumn column, SchemaColumn actual)
    {
        if (!ClrTypes.TryGetValue(actual.DataType, out var arrivesAs))
        {
            return null;
        }

        var expected = column.ValueType;

        var fits = expected == arrivesAs
            || (expected.IsEnum && (Enum.GetUnderlyingType(expected) == arrivesAs || arrivesAs == typeof(string)))
            || (expected == typeof(char) && arrivesAs == typeof(string))
            || expected == typeof(DateOnly)
            || expected == typeof(TimeOnly)
            || SqlMapper.HasTypeHandler(expected);

        return fits ? null : arrivesAs;
    }
}
