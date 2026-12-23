using Microsoft.Extensions.Logging;

namespace Sql2Mcp.Core;

internal static partial class Log
{
    public const string Category = "Sql2Mcp";

    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "Query {Query} returned {Rows} rows in {DurationMs} ms. Parameters: {Parameters}")]
    public static partial void QueryCompleted(ILogger logger, string query, int rows, long durationMs, string parameters);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error,
        Message = "Query {Query} failed after {DurationMs} ms. Parameters: {Parameters}")]
    public static partial void QueryFailed(ILogger logger, Exception exception, string query, long durationMs, string parameters);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning,
        Message = "Query {Query} was cancelled after {DurationMs} ms because it exceeded the timeout of {TimeoutSeconds} seconds. Parameters: {Parameters}")]
    public static partial void QueryTimedOut(ILogger logger, string query, long durationMs, int timeoutSeconds, string parameters);

    [LoggerMessage(EventId = 4, Level = LogLevel.Debug, Message = "Query {Query} runs: {Sql}")]
    public static partial void QueryStarting(ILogger logger, string query, string sql);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning,
        Message = "Gate {Gate} allows column '{Column}', which looks sensitive. If this is intended, confirm it with AllowSensitive(...).")]
    public static partial void SensitiveColumn(ILogger logger, string gate, string column);

    [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "sql2mcp checked {Gates} gates against the database, all fine.")]
    public static partial void GatesValidated(ILogger logger, int gates);
}
