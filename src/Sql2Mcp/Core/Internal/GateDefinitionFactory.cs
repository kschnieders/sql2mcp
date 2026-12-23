using System.ComponentModel;
using System.Reflection;

namespace Sql2Mcp.Core;

/// <summary>
/// Turns what was set in <c>Configure</c> into a <see cref="GateDefinition"/> and collects everything
/// that is wrong along the way. Nothing is thrown here, so that all errors can be reported at once at startup.
/// </summary>
internal static class GateDefinitionFactory
{
    public static GateDefinition Create(Type gateType, Type rowType, TableSettings settings, Sql2McpOptions options)
    {
        var displayName = DisplayNameOf(gateType, rowType);
        var problems = new List<GateProblem>();

        void Report(string message, string? hint = null) => problems.Add(new GateProblem(displayName, message, hint));

        foreach (var (message, hint) in settings.Problems)
        {
            Report(message, hint);
        }

        if (string.IsNullOrWhiteSpace(settings.Table))
        {
            Report("no table is set.", "Call table.FromTable(\"...\") in Configure.");
        }

        var allowed = settings.Columns.Where(c => c.Allowed).ToList();

        if (allowed.Count == 0)
        {
            Report("no columns are allowed.", "Nothing is readable by default. Call table.Allow(...) in Configure.");
        }

        foreach (var column in settings.Columns.Where(c => !c.Allowed))
        {
            Report(
                $"property '{column.Property.Name}' has a column name or description but is not allowed.",
                "Add it to table.Allow(...) or remove the extra configuration.");
        }

        var usesConstructor = rowType.GetConstructor(Type.EmptyTypes) is null;
        var ordered = usesConstructor
            ? OrderByConstructor(rowType, allowed, Report)
            : CheckSetters(allowed, Report);

        var columns = ordered
            .Select(c => new GateColumn(c.Property, c.ColumnName ?? c.Property.Name, c.Description ?? DescriptionOf(c.Property)))
            .ToList();

        var name = NameConverter.ToSnakeCase(settings.Name ?? settings.Table ?? displayName);

        if (name.Length == 0)
        {
            Report("the gate name contains no letters or digits.", "Set a readable name with table.Name(\"...\").");
        }

        return new GateDefinition
        {
            GateType = gateType,
            RowType = rowType,
            DisplayName = displayName,
            Name = name,
            Schema = settings.Schema,
            Table = settings.Table ?? string.Empty,
            Description = settings.Description,
            Columns = columns,
            Key = FindKey(rowType, settings, columns, Report),
            MaxRows = settings.MaxRows ?? options.DefaultMaxRows,
            TimeoutSeconds = ToWholeSeconds(settings.Timeout ?? options.DefaultTimeout),
            Queries = DiscoverQueries(gateType, rowType, Report),
            UsesConstructor = usesConstructor,
            Problems = problems,
            UnconfirmedSensitiveColumns = FindUnconfirmedSensitive(ordered, columns),
        };
    }

    // Bei [Gate]-Typen heißt die Gate-Klasse immer Gate<T>. In einer Fehlermeldung hilft das keinem,
    // deshalb nehmen wir dort den Namen der eigenen Klasse.
    private static string DisplayNameOf(Type gateType, Type rowType) =>
        gateType.IsGenericType ? rowType.Name : gateType.Name;

    private static List<ColumnSettings> CheckSetters(List<ColumnSettings> allowed, Action<string, string?> report)
    {
        foreach (var column in allowed.Where(c => !c.Property.CanWrite))
        {
            report(
                $"property '{column.Property.Name}' has no setter, so it cannot be filled from the database.",
                "Add a setter or an init accessor.");
        }

        return allowed;
    }

    /// <summary>
    /// Dapper fills records without a parameterless constructor through their constructor. That only works
    /// if the query returns exactly its parameters, in the same order.
    /// </summary>
    private static List<ColumnSettings> OrderByConstructor(Type rowType, List<ColumnSettings> allowed, Action<string, string?> report)
    {
        var allowedNames = allowed.Select(c => c.Property.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var constructor = rowType.GetConstructors()
            .FirstOrDefault(c => allowedNames.SetEquals(c.GetParameters().Select(p => p.Name ?? string.Empty)));

        if (constructor is not null)
        {
            return [.. constructor.GetParameters().Select(p => allowed.First(c => string.Equals(c.Property.Name, p.Name, StringComparison.OrdinalIgnoreCase)))];
        }

        if (allowed.Count > 0)
        {
            report(
                $"'{rowType.Name}' has no parameterless constructor, so the allowed columns must match the parameters of one constructor exactly.",
                $"Allowed: {string.Join(", ", allowedNames)}. Use a class with settable properties if you want to leave some out.");
        }

        return allowed;
    }

    private static GateColumn? FindKey(Type rowType, TableSettings settings, List<GateColumn> columns, Action<string, string?> report)
    {
        if (settings.Key is not null)
        {
            var key = columns.FirstOrDefault(c => c.PropertyName == settings.Key.Name);

            if (key is null)
            {
                // Die Suche nach ID filtert nach dieser Spalte. Wäre sie nicht freigegeben,
                // könnte man über den Filter Werte erraten, die man gar nicht sehen darf.
                report($"key '{settings.Key.Name}' is not allowed.", "Add it to table.Allow(...) as well.");
            }

            return key;
        }

        // Ohne Angabe gilt die übliche Konvention: "Id" oder "<Typname>Id".
        return columns.FirstOrDefault(c => string.Equals(c.PropertyName, "Id", StringComparison.OrdinalIgnoreCase))
            ?? columns.FirstOrDefault(c => string.Equals(c.PropertyName, rowType.Name + "Id", StringComparison.OrdinalIgnoreCase));
    }

    private static List<GateQueryDefinition> DiscoverQueries(Type gateType, Type rowType, Action<string, string?> report)
    {
        var queries = new List<GateQueryDefinition>();
        var methods = gateType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        foreach (var method in methods)
        {
            var attribute = method.GetCustomAttribute<GateQueryAttribute>();

            if (attribute is null)
            {
                continue;
            }

            var name = attribute.Name is null ? NameConverter.ToQueryName(method.Name) : NameConverter.ToSnakeCase(attribute.Name);

            if (!method.IsPublic)
            {
                report($"query method '{method.Name}' must be public.", null);
            }
            else if (!ReturnsRows(method.ReturnType, rowType))
            {
                // Sonst könnte eine Abfrage beliebige Typen zurückgeben, und die Spaltenfreigabe wäre umgangen.
                report(
                    $"query method '{method.Name}' must return Task<{rowType.Name}?> or a Task of a collection of {rowType.Name}.",
                    $"Return the result of QueryAsync(...), for example Task<List<{rowType.Name}>>.");
            }
            else if (name is DefaultQueries.List or DefaultQueries.ById)
            {
                report($"query method '{method.Name}' would be named '{name}', which is taken by a default query.", "Rename the method or set Name on [GateQuery].");
            }
            else if (queries.Any(q => q.Name == name))
            {
                report($"more than one query is named '{name}'.", "Rename one of the methods or set Name on [GateQuery].");
            }
            else if (FirstUnsupportedParameter(method) is { } parameter)
            {
                report(
                    $"parameter '{parameter.Name}' of query method '{method.Name}' has type {parameter.ParameterType.Name}, which is not supported.",
                    "Use simple types such as string, int, decimal, bool, DateTime, Guid or an enum.");
            }
            else
            {
                queries.Add(new GateQueryDefinition
                {
                    Name = name,
                    Description = attribute.Description,
                    Method = method,
                    Parameters = method.GetParameters(),
                });
            }
        }

        // Reflection garantiert keine feste Reihenfolge. Sortiert bleibt die Tool-Liste zwischen zwei Starts gleich.
        return [.. queries.OrderBy(q => q.Name, StringComparer.Ordinal)];
    }

    private static bool ReturnsRows(Type returnType, Type rowType)
    {
        if (!returnType.IsGenericType || returnType.GetGenericTypeDefinition() != typeof(Task<>))
        {
            return false;
        }

        var result = returnType.GetGenericArguments()[0];
        return result == rowType || typeof(IEnumerable<>).MakeGenericType(rowType).IsAssignableFrom(result);
    }

    private static ParameterInfo? FirstUnsupportedParameter(MethodInfo method) =>
        method.GetParameters().FirstOrDefault(p =>
            p.ParameterType != typeof(CancellationToken) && !QueryParameterTypes.IsSupported(p.ParameterType));

    private static List<GateColumn> FindUnconfirmedSensitive(List<ColumnSettings> settings, List<GateColumn> columns) =>
        [.. settings
            .Zip(columns)
            .Where(pair => !pair.First.SensitiveConfirmed)
            .Where(pair => SensitiveNames.LooksSensitive(pair.Second.PropertyName) || SensitiveNames.LooksSensitive(pair.Second.ColumnName))
            .Select(pair => pair.Second)];

    private static string? DescriptionOf(PropertyInfo property) =>
        property.GetCustomAttribute<DescriptionAttribute>()?.Description;

    // ADO.NET kennt beim Timeout nur ganze Sekunden, und 0 bedeutet dort "ohne Limit".
    // Deshalb runden wir auf und gehen nie unter eine Sekunde.
    private static int ToWholeSeconds(TimeSpan timeout) => Math.Max(1, (int)Math.Ceiling(timeout.TotalSeconds));
}
