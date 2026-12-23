using System.Reflection;
using System.Text.Json;
using Sql2Mcp.Core;

namespace Sql2Mcp.Mcp;

/// <summary>
/// An error in the arguments of a tool call. The text goes back to the AI assistant so that it can
/// fix its call, which is why it only contains what the assistant is allowed to see anyway.
/// </summary>
internal sealed class ToolArgumentException(string message) : Exception(message);

internal static class ToolArguments
{
    private static readonly Dictionary<string, FilterOperator> Operators = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eq"] = FilterOperator.Equal,
        ["ne"] = FilterOperator.NotEqual,
        ["gt"] = FilterOperator.GreaterThan,
        ["ge"] = FilterOperator.GreaterThanOrEqual,
        ["lt"] = FilterOperator.LessThan,
        ["le"] = FilterOperator.LessThanOrEqual,
        ["contains"] = FilterOperator.Contains,
        ["startsWith"] = FilterOperator.StartsWith,
        ["endsWith"] = FilterOperator.EndsWith,
    };

    public static IEnumerable<string> OperatorNames => Operators.Keys;

    public static GateFilter ReadFilter(IReadOnlyDictionary<string, JsonElement> arguments)
    {
        RejectUnknown(arguments, "filters", "orderBy", "descending", "limit");

        var filter = new GateFilter();

        if (TryGet(arguments, "filters", out var filters))
        {
            if (filters.ValueKind != JsonValueKind.Array)
            {
                throw new ToolArgumentException("Argument 'filters' must be a list.");
            }

            foreach (var item in filters.EnumerateArray())
            {
                AddCondition(filter, item);
            }
        }

        if (TryGet(arguments, "orderBy", out var orderBy))
        {
            var descending = TryGet(arguments, "descending", out var flag) && Convert<bool>(flag, "descending");
            filter.OrderBy(Convert<string>(orderBy, "orderBy"), descending);
        }

        if (TryGet(arguments, "limit", out var limit))
        {
            var count = Convert<int>(limit, "limit");

            if (count <= 0)
            {
                throw new ToolArgumentException("Argument 'limit' must be greater than zero.");
            }

            filter.Take(count);
        }

        return filter;
    }

    public static object ReadId(IReadOnlyDictionary<string, JsonElement> arguments)
    {
        RejectUnknown(arguments, "id");

        return TryGet(arguments, "id", out var id) && ToValue(id, "id") is { } value
            ? value
            : throw new ToolArgumentException("Argument 'id' is required.");
    }

    /// <summary>Maps the arguments to the parameters of a custom query method.</summary>
    public static object?[] Bind(GateQueryDefinition query, IReadOnlyDictionary<string, JsonElement> arguments, CancellationToken cancellationToken)
    {
        var exposed = query.Parameters.Where(IsExposed).ToList();
        RejectUnknown(arguments, [.. exposed.Select(p => p.Name!)]);

        var values = new object?[query.Parameters.Count];

        for (var i = 0; i < values.Length; i++)
        {
            var parameter = query.Parameters[i];

            if (!IsExposed(parameter))
            {
                // Das CancellationToken kommt vom Server und nicht vom Assistenten.
                values[i] = cancellationToken;
            }
            else if (TryGet(arguments, parameter.Name!, out var element))
            {
                values[i] = ConvertTo(parameter.ParameterType, element, parameter.Name!);
            }
            else if (parameter.HasDefaultValue)
            {
                values[i] = parameter.DefaultValue;
            }
            else if (IsRequired(parameter))
            {
                throw new ToolArgumentException($"Argument '{parameter.Name}' is required.");
            }
        }

        return values;
    }

    public static bool IsExposed(ParameterInfo parameter) => parameter.ParameterType != typeof(CancellationToken);

    public static bool IsRequired(ParameterInfo parameter)
    {
        if (parameter.HasDefaultValue || Nullable.GetUnderlyingType(parameter.ParameterType) is not null)
        {
            return false;
        }

        // "string? city" und "string city" sind zur Laufzeit derselbe Typ. Der Unterschied steckt nur
        // in den Nullable-Annotationen, und die liest NullabilityInfoContext aus.
        return parameter.ParameterType.IsValueType
            || new NullabilityInfoContext().Create(parameter).WriteState != NullabilityState.Nullable;
    }

    private static void AddCondition(GateFilter filter, JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("column", out var column))
        {
            throw new ToolArgumentException("Each filter needs a 'column' and a 'value'.");
        }

        var filterOperator = FilterOperator.Equal;

        if (item.TryGetProperty("operator", out var name) && name.ValueKind != JsonValueKind.Null)
        {
            if (!Operators.TryGetValue(Convert<string>(name, "operator"), out filterOperator))
            {
                throw new ToolArgumentException($"Unknown operator. Use one of: {string.Join(", ", Operators.Keys)}.");
            }
        }

        var value = item.TryGetProperty("value", out var element) ? ToValue(element, "value") : null;
        filter.Where(Convert<string>(column, "column"), filterOperator, value);
    }

    private static bool TryGet(IReadOnlyDictionary<string, JsonElement> arguments, string name, out JsonElement element) =>
        arguments.TryGetValue(name, out element) && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

    // Ein vertippter Argumentname würde sonst einfach ignoriert, und der Assistent bekäme
    // ungefilterte Daten, ohne zu merken, dass sein Filter nie angekommen ist.
    private static void RejectUnknown(IReadOnlyDictionary<string, JsonElement> arguments, params string[] known)
    {
        var unknown = arguments.Keys.FirstOrDefault(key => !known.Contains(key, StringComparer.Ordinal));

        if (unknown is not null)
        {
            throw new ToolArgumentException(known.Length == 0
                ? $"Unknown argument '{unknown}'. This tool takes no arguments."
                : $"Unknown argument '{unknown}'. Allowed: {string.Join(", ", known)}.");
        }
    }

    private static T Convert<T>(JsonElement element, string name) => (T)ConvertTo(typeof(T), element, name)!;

    private static object? ConvertTo(Type type, JsonElement element, string name)
    {
        var value = ToValue(element, name);

        return value is not null && ValueConverter.TryConvert(value, type, out var converted)
            ? converted
            : throw new ToolArgumentException($"Argument '{name}' must be {ValueConverter.Describe(type)}.");
    }

    private static object? ToValue(JsonElement element, string name) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.Number when element.TryGetInt64(out var whole) => whole,
        JsonValueKind.Number when element.TryGetDecimal(out var number) => number,
        JsonValueKind.Number => element.GetDouble(),
        _ => throw new ToolArgumentException($"Argument '{name}' must be a single value, not a list or an object."),
    };
}
