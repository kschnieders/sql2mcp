using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Sql2Mcp.Core;

/// <summary>
/// Checks all gates at startup. Hosted services start before the web server accepts requests,
/// so a broken gate stops the application before anyone can query it.
/// </summary>
internal sealed class StartupValidator(
    Sql2McpOptions options,
    GateRegistry registry,
    IGateDatabase database,
    ILoggerFactory loggerFactory) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.ValidateOnStartup)
        {
            return;
        }

        var gates = registry.GetAll();

        var problems = gates.SelectMany(g => g.Problems).ToList();
        problems.AddRange(GateRegistry.FindNameConflicts(gates));

        // Gegen die Datenbank prüfen wir nur Gates, die für sich genommen in Ordnung sind.
        // Bei den anderen kämen sonst Folgefehler dazu, die nur vom eigentlichen Problem ablenken.
        var checkable = gates.Where(g => g.Problems.Count == 0).ToList();

        if (checkable.Count > 0)
        {
            var schema = await ReadSchemaAsync(problems, cancellationToken).ConfigureAwait(false);
            problems.AddRange(checkable.SelectMany(gate => SchemaValidator.Validate(gate, schema)));
        }

        if (problems.Count > 0)
        {
            throw new GateValidationException(problems);
        }

        Log.GatesValidated(loggerFactory.CreateLogger(Log.Category), gates.Count);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task<DatabaseSchema> ReadSchemaAsync(List<GateProblem> problemsSoFar, CancellationToken cancellationToken)
    {
        try
        {
            return new DatabaseSchema(await database.ReadSchemaAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception) when (problemsSoFar.Count > 0)
        {
            // Die Datenbank ist nicht erreichbar, aber wir wissen schon von Konfigurationsfehlern.
            // Die sind für den Entwickler die nützlichere Meldung, also zeigen wir die.
            throw new GateValidationException(problemsSoFar);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                "sql2mcp could not read the database schema to check the gates. Make sure the connection string is " +
                "correct and the database is reachable. To start without this check, set ValidateOnStartup to false.",
                ex);
        }
    }
}
