using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sql2Mcp.Core;

namespace Sql2Mcp;

/// <summary>Adds sql2mcp to the services of the application.</summary>
public static class Sql2McpServiceCollectionExtensions
{
    /// <summary>
    /// Sets up sql2mcp. After that, register your gates on the builder it returns.
    /// </summary>
    /// <param name="services">The services of the application.</param>
    /// <param name="configure">The settings. At least <c>options.UseSqlServer(...)</c> is needed.</param>
    /// <exception cref="InvalidOperationException">No database was configured, or the method was called twice.</exception>
    public static Sql2McpBuilder AddSql2Mcp(this IServiceCollection services, Action<Sql2McpOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(GateCatalog)))
        {
            throw new InvalidOperationException("AddSql2Mcp was already called. Call it once and register all gates on the builder it returns.");
        }

        // Die Optionen werden sofort ausgewertet und nicht erst beim ersten Zugriff.
        // Fehlt die Verbindungszeichenfolge, soll das hier auffallen und nicht bei der ersten Abfrage.
        var options = new Sql2McpOptions();
        configure(options);

        if (options.ConnectionString is null)
        {
            throw new InvalidOperationException("No database is configured. Call options.UseSqlServer(connectionString) in AddSql2Mcp.");
        }

        var catalog = new GateCatalog();

        services.AddLogging();
        services.AddSingleton(options);
        services.AddSingleton(catalog);
        services.TryAddSingleton<IGateDatabase>(new SqlServerDatabase(options.ConnectionString));
        services.AddSingleton<GateRegistry>();
        services.AddSingleton<GateRuntime>();
        services.AddHostedService<StartupValidator>();

        return new Sql2McpBuilder(services, catalog);
    }
}
