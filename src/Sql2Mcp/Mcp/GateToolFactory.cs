using System.Collections;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using Sql2Mcp.Core;

namespace Sql2Mcp.Mcp;

/// <summary>Builds the tools for a gate: name, description, input schema and the code that runs behind them.</summary>
internal static class GateToolFactory
{
    public static IEnumerable<GateTool> Create(GateDefinition gate, ILogger logger)
    {
        yield return new GateTool(
            Describe(gate, DefaultQueries.List, $"{Subject(gate)} Returns up to {gate.MaxRows} rows per call.", ListSchema(gate)),
            gate,
            (instance, arguments, cancellationToken) => instance.ListRowsAsync(ToolArguments.ReadFilter(arguments), cancellationToken),
            flagLimit: true,
            logger);

        if (gate.Key is { } key)
        {
            var schema = ObjectSchema(new JsonObject { ["id"] = ValueSchema(key.Property.PropertyType, key.Description) }, ["id"]);

            yield return new GateTool(
                Describe(gate, DefaultQueries.ById, $"Looks up a single row by its {key.PropertyName}. Returns no rows if it does not exist.", schema),
                gate,
                async (instance, arguments, cancellationToken) =>
                {
                    var row = await instance.GetRowByIdAsync(ToolArguments.ReadId(arguments), cancellationToken).ConfigureAwait(false);
                    return row is null ? [] : [row];
                },
                flagLimit: false,
                logger);
        }

        foreach (var query in gate.Queries)
        {
            yield return new GateTool(
                Describe(gate, query.Name, $"{query.Description} Returns up to {gate.MaxRows} rows per call.", QuerySchema(query)),
                gate,
                (instance, arguments, cancellationToken) => InvokeAsync(instance, query, arguments, cancellationToken),
                flagLimit: true,
                logger);
        }
    }

    private static Tool Describe(GateDefinition gate, string queryName, string description, JsonElement inputSchema) => new()
    {
        Name = gate.QualifiedName(queryName),
        Description = $"{description} Columns: {Columns(gate)}.",
        InputSchema = inputSchema,

        // Clients zeigen damit an, dass das Tool nur liest. Manche fragen bei solchen Tools dann nicht jedes Mal nach.
        Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static string Subject(GateDefinition gate) => gate.Description ?? $"Lists rows from {gate.Table}.";

    private static string Columns(GateDefinition gate) =>
        string.Join(", ", gate.Columns.Select(c => c.Description is null ? c.PropertyName : $"{c.PropertyName} ({c.Description})"));

    private static JsonElement ListSchema(GateDefinition gate)
    {
        JsonArray ColumnNames() => [.. gate.Columns.Select(c => JsonValue.Create(c.PropertyName))];

        var condition = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["column"] = new JsonObject { ["type"] = "string", ["enum"] = ColumnNames() },
                ["operator"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray([.. ToolArguments.OperatorNames.Select(name => JsonValue.Create(name))]),
                    ["description"] = "Defaults to eq. contains, startsWith and endsWith only work on text columns.",
                },
                ["value"] = new JsonObject { ["description"] = "The value to compare with. Use null with eq or ne to find empty fields." },
            },
            ["required"] = new JsonArray("column", "value"),
        };

        return ObjectSchema(new JsonObject
        {
            ["filters"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Conditions that a row must meet. All of them have to match.",
                ["items"] = condition,
            },
            ["orderBy"] = new JsonObject { ["type"] = "string", ["enum"] = ColumnNames(), ["description"] = "Column to sort by." },
            ["descending"] = new JsonObject { ["type"] = "boolean", ["description"] = "Sort from highest to lowest." },
            ["limit"] = new JsonObject
            {
                ["type"] = "integer",
                ["minimum"] = 1,
                ["maximum"] = gate.MaxRows,
                ["description"] = "Maximum number of rows to return.",
            },
        });
    }

    private static JsonElement QuerySchema(GateQueryDefinition query)
    {
        var parameters = query.Parameters.Where(ToolArguments.IsExposed).ToList();
        var properties = new JsonObject();

        foreach (var parameter in parameters)
        {
            properties[parameter.Name!] = ValueSchema(parameter.ParameterType, parameter.GetCustomAttribute<DescriptionAttribute>()?.Description);
        }

        return ObjectSchema(properties, [.. parameters.Where(ToolArguments.IsRequired).Select(p => p.Name!)]);
    }

    private static JsonElement ObjectSchema(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };

        if (required.Length > 0)
        {
            schema["required"] = new JsonArray([.. required.Select(name => JsonValue.Create(name))]);
        }

        return JsonSerializer.SerializeToElement(schema);
    }

    private static JsonObject ValueSchema(Type type, string? description)
    {
        var actual = Nullable.GetUnderlyingType(type) ?? type;
        var schema = new JsonObject();

        if (actual.IsEnum)
        {
            schema["type"] = "string";
            schema["enum"] = new JsonArray([.. Enum.GetNames(actual).Select(name => JsonValue.Create(name))]);
        }
        else
        {
            var (name, format) = Type.GetTypeCode(actual) switch
            {
                TypeCode.Boolean => ("boolean", null),
                TypeCode.Byte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 => ("integer", null),
                TypeCode.Single or TypeCode.Double or TypeCode.Decimal => ("number", null),
                TypeCode.DateTime => ("string", "date-time"),
                _ when actual == typeof(DateTimeOffset) => ("string", "date-time"),
                _ when actual == typeof(DateOnly) => ("string", "date"),
                _ when actual == typeof(TimeOnly) => ("string", "time"),
                _ when actual == typeof(Guid) => ("string", "uuid"),
                _ => ("string", (string?)null),
            };

            schema["type"] = name;

            if (format is not null)
            {
                schema["format"] = format;
            }
        }

        if (description is not null)
        {
            schema["description"] = description;
        }

        return schema;
    }

    private static async Task<IReadOnlyList<object>> InvokeAsync(
        IGate gate,
        GateQueryDefinition query,
        IReadOnlyDictionary<string, JsonElement> arguments,
        CancellationToken cancellationToken)
    {
        var task = (Task)query.Method.Invoke(gate, ToolArguments.Bind(query, arguments, cancellationToken))!;
        await task.ConfigureAwait(false);

        // Der Rückgabetyp wurde beim Start geprüft: Task<T> oder Task einer Sammlung von T.
        // Mehr als diese beiden Fälle kann hier deshalb nicht ankommen.
        var result = task.GetType().GetProperty(nameof(Task<object>.Result))!.GetValue(task);

        return result switch
        {
            null => [],
            IEnumerable rows => [.. rows.Cast<object>()],
            _ => [result],
        };
    }
}
