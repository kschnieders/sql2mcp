using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Sql2Mcp.Core;

/// <summary>
/// Runs queries and writes the log for them. Every gate gets this instance when it is created.
/// </summary>
internal sealed class GateRuntime(
    Sql2McpOptions options,
    IGateDatabase database,
    GateRegistry registry,
    ILoggerFactory loggerFactory)
{
    private readonly ILogger _logger = loggerFactory.CreateLogger(Log.Category);

    public GateDefinition DefinitionOf(IGate gate)
    {
        var definition = registry.Get(gate);

        // Normalerweise hat die Startprüfung das längst abgefangen. Ist sie abgeschaltet,
        // soll ein kaputtes Gate trotzdem nicht einfach irgendein SQL losschicken.
        if (definition.Problems.Count > 0)
        {
            throw new GateValidationException(definition.Problems);
        }

        return definition;
    }

    public async Task<List<T>> RunAsync<T>(GateDefinition gate, string queryName, BuiltQuery query, CancellationToken cancellationToken)
    {
        var name = gate.QualifiedName(queryName);
        var started = Stopwatch.GetTimestamp();

        Log.QueryStarting(_logger, name, query.Sql);

        try
        {
            var rows = await database
                .QueryAsync<T>(query.Sql, query.Parameters, gate.TimeoutSeconds, cancellationToken)
                .ConfigureAwait(false);

            Log.QueryCompleted(_logger, name, rows.Count, ElapsedMs(started), Describe(query));
            return rows;
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested)
        {
            // Der Aufrufer hat abgebrochen. Das ist kein Fehler der Abfrage, also reichen wir es auch so weiter.
            throw new OperationCanceledException($"Query '{name}' was cancelled.", ex, cancellationToken);
        }
        catch (TimeoutException ex)
        {
            Log.QueryTimedOut(_logger, name, ElapsedMs(started), gate.TimeoutSeconds, Describe(query));

            throw new GateQueryException(
                $"Query '{name}' was cancelled because it took longer than {gate.TimeoutSeconds} seconds.", timedOut: true, ex);
        }
        catch (Exception ex)
        {
            Log.QueryFailed(_logger, ex, name, ElapsedMs(started), Describe(query));

            throw new GateQueryException($"Query '{name}' failed. See the inner exception for details.", timedOut: false, ex);
        }
    }

    private static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private string Describe(BuiltQuery query)
    {
        if (query.LoggedParameters.Count == 0)
        {
            return "none";
        }

        // Ohne ausdrückliche Freigabe stehen nur die Namen im Log. In den Werten stecken
        // Kundennamen, E-Mail-Adressen und Ähnliches, und Logs landen an vielen Orten.
        return options.LogParameterValues
            ? string.Join(", ", query.LoggedParameters.Select(p => $"{p.Key}={Format(p.Value)}"))
            : string.Join(", ", query.LoggedParameters.Select(p => p.Key));
    }

    private static string Format(object? value) => value switch
    {
        null => "null",
        string text => $"'{text}'",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
