using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Sql2Mcp.Core;

/// <summary>The list of registered gate types. Filled while the services are set up.</summary>
internal sealed class GateCatalog
{
    public List<Type> GateTypes { get; } = [];
}

/// <summary>Keeps the finished definition for each gate type.</summary>
internal sealed class GateRegistry(
    GateCatalog catalog,
    Sql2McpOptions options,
    IServiceScopeFactory scopeFactory,
    ILoggerFactory loggerFactory)
{
    private readonly ConcurrentDictionary<Type, Lazy<GateDefinition>> _definitions = new();
    private readonly ILogger _logger = loggerFactory.CreateLogger(Log.Category);

    public GateDefinition Get(IGate gate) =>
        // Lazy, weil GetOrAdd die Factory bei gleichzeitigen Aufrufen mehrfach laufen lassen darf.
        // Configure soll aber genau einmal laufen, sonst stehen die Warnungen doppelt im Log.
        _definitions.GetOrAdd(gate.GetType(), _ => new Lazy<GateDefinition>(() => Build(gate))).Value;

    public IReadOnlyList<GateDefinition> GetAll()
    {
        // Gates dürfen eigene Abhängigkeiten haben, auch solche mit Scope. Deshalb holen wir sie
        // hier ganz normal über den Container, statt sie selbst zu erzeugen.
        using var scope = scopeFactory.CreateScope();

        return [.. catalog.GateTypes.Select(type => Get((IGate)scope.ServiceProvider.GetRequiredService(type)))];
    }

    /// <summary>
    /// Finds queries that would end up with the same name. This can also happen across two gates:
    /// <c>orders</c> with <c>open_list</c> and <c>orders_open</c> with <c>list</c> both give <c>orders_open_list</c>.
    /// </summary>
    public static List<GateProblem> FindNameConflicts(IReadOnlyList<GateDefinition> gates)
    {
        var problems = new List<GateProblem>();
        var seen = new Dictionary<string, GateDefinition>(StringComparer.Ordinal);

        foreach (var gate in gates)
        {
            foreach (var name in gate.QueryNames().Select(gate.QualifiedName))
            {
                if (seen.TryAdd(name, gate))
                {
                    continue;
                }

                problems.Add(new GateProblem(
                    gate.DisplayName,
                    $"query '{name}' is also defined by {seen[name].DisplayName}.",
                    "Give one of the gates its own name with table.Name(\"...\")."));
            }
        }

        return problems;
    }

    private GateDefinition Build(IGate gate)
    {
        var definition = gate.BuildDefinition(options);

        foreach (var column in definition.UnconfirmedSensitiveColumns)
        {
            Log.SensitiveColumn(_logger, definition.DisplayName, column.PropertyName);
        }

        return definition;
    }
}
