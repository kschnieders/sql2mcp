using Sql2Mcp.Core;

namespace Sql2Mcp;

/// <summary>
/// Thrown when at least one gate is configured incorrectly or does not match the database.
/// The message lists all problems that were found at once.
/// </summary>
public sealed class GateValidationException : Exception
{
    internal GateValidationException(IReadOnlyList<GateProblem> problems)
        : base(GateProblem.FormatAll(problems))
    {
        Problems = [.. problems.Select(p => p.ToString())];
    }

    /// <summary>The individual problems as text, one per entry.</summary>
    public IReadOnlyList<string> Problems { get; }
}

/// <summary>
/// Thrown when a query fails at the database or takes too long.
/// </summary>
/// <remarks>
/// The message itself deliberately says nothing about SQL or the connection.
/// The details are in the <see cref="Exception.InnerException"/> and in the log.
/// </remarks>
public sealed class GateQueryException : Exception
{
    internal GateQueryException(string message, bool timedOut, Exception innerException)
        : base(message, innerException)
    {
        TimedOut = timedOut;
    }

    /// <summary><see langword="true"/> if the query failed because it hit the timeout.</summary>
    public bool TimedOut { get; }
}

/// <summary>
/// Thrown when a filter uses a column that is not allowed,
/// or when a value does not fit the type of the column.
/// </summary>
public sealed class GateFilterException : ArgumentException
{
    internal GateFilterException(string message)
        : base(message)
    {
    }
}
