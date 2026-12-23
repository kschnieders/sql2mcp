using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Sql2Mcp.Core;

namespace Sql2Mcp;

/// <summary>Registers gates. Returned by <c>AddSql2Mcp</c>.</summary>
public sealed class Sql2McpBuilder
{
    private readonly GateCatalog _catalog;

    internal Sql2McpBuilder(IServiceCollection services, GateCatalog catalog)
    {
        Services = services;
        _catalog = catalog;
    }

    /// <summary>The services of the application, in case an extension wants to register something as well.</summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// Registers a single gate. <typeparamref name="T"/> is either your own
    /// <see cref="GateTable{T}"/> class or a class marked with <see cref="GateAttribute"/>.
    /// </summary>
    /// <typeparam name="T">The gate class or the marked data class.</typeparam>
    public Sql2McpBuilder AddGate<T>()
        where T : class
    {
        var gateType = GateTypeFor(typeof(T)) ?? throw new ArgumentException(
            $"'{typeof(T).Name}' is neither a GateTable<T> nor marked with [Gate].", nameof(T));

        Register(gateType);
        return this;
    }

    /// <summary>
    /// Registers all gates from the assembly that contains <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">Any type from the assembly you want to scan.</typeparam>
    public Sql2McpBuilder AddGatesFromAssemblyContaining<T>() => AddGatesFromAssembly(typeof(T).Assembly);

    /// <summary>
    /// Registers all <see cref="GateTable{T}"/> classes and all classes marked with <see cref="GateAttribute"/> from the assembly.
    /// </summary>
    /// <param name="assembly">The assembly to scan.</param>
    public Sql2McpBuilder AddGatesFromAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        // Nach Namen sortiert, damit die Reihenfolge (und damit die Tool-Liste) nicht davon abhängt,
        // wie der Compiler die Typen gerade abgelegt hat.
        var gateTypes = assembly.GetTypes()
            .Select(GateTypeFor)
            .OfType<Type>()
            .OrderBy(type => type.FullName, StringComparer.Ordinal);

        foreach (var gateType in gateTypes)
        {
            Register(gateType);
        }

        return this;
    }

    private static Type? GateTypeFor(Type type)
    {
        if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition)
        {
            return null;
        }

        if (typeof(IGate).IsAssignableFrom(type))
        {
            return type;
        }

        return type.IsDefined(typeof(GateAttribute), inherit: false) ? typeof(Gate<>).MakeGenericType(type) : null;
    }

    private void Register(Type gateType)
    {
        // Wer ein Gate einzeln und zusätzlich über die Assembly registriert, soll es nicht doppelt bekommen.
        if (_catalog.GateTypes.Contains(gateType))
        {
            return;
        }

        _catalog.GateTypes.Add(gateType);

        // Transient, damit sich ein Gate überall injizieren lässt, auch in Singletons.
        // Teuer ist das nicht: Die Konfiguration liegt in der Registry und wird nicht pro Instanz neu gebaut.
        Services.AddTransient(gateType, provider =>
        {
            // Über die Factory statt über den Konstruktor, damit eigene Gates keinen Konstruktor
            // durchreichen müssen, nur damit die Basisklasse an ihre Dienste kommt.
            var gate = (IGate)ActivatorUtilities.CreateInstance(provider, gateType);
            gate.Attach(provider.GetRequiredService<GateRuntime>());
            return gate;
        });
    }
}
