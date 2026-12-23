namespace Sql2Mcp;

/// <summary>
/// Filter, sort order and row count for <see cref="GateTable{T}.ListAsync"/>.
/// </summary>
/// <remarks>
/// Columns are addressed by their property name, most easily with <c>nameof(Customer.City)</c>.
/// Only allowed columns can be used. Anything else is rejected with a <see cref="GateFilterException"/>.
/// </remarks>
/// <example>
/// <code>
/// var filter = new GateFilter()
///     .Where(nameof(Customer.City), "Berlin")
///     .OrderBy(nameof(Customer.Name))
///     .Take(10);
/// </code>
/// </example>
public sealed class GateFilter
{
    internal List<FilterCondition> Conditions { get; } = [];

    internal string? OrderColumn { get; private set; }

    internal bool Descending { get; private set; }

    internal int? Limit { get; private set; }

    /// <summary>Keeps only rows where the column has exactly this value.</summary>
    /// <param name="column">Property name of the column.</param>
    /// <param name="value">The value to look for. <see langword="null"/> finds empty fields.</param>
    public GateFilter Where(string column, object? value) => Where(column, FilterOperator.Equal, value);

    /// <summary>Adds a condition. Several conditions are combined with AND.</summary>
    /// <param name="column">Property name of the column.</param>
    /// <param name="filterOperator">The kind of comparison.</param>
    /// <param name="value">The value to compare with. It always goes into the query as a parameter, never as SQL text.</param>
    public GateFilter Where(string column, FilterOperator filterOperator, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(column);

        Conditions.Add(new FilterCondition(column, filterOperator, value));
        return this;
    }

    /// <summary>Sorts the result by an allowed column.</summary>
    /// <param name="column">Property name of the column.</param>
    /// <param name="descending"><see langword="true"/> to sort from highest to lowest.</param>
    public GateFilter OrderBy(string column, bool descending = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(column);

        OrderColumn = column;
        Descending = descending;
        return this;
    }

    /// <summary>
    /// Limits the number of rows. This can only go below the limit of the gate, never above it.
    /// </summary>
    /// <param name="count">The number of rows you want. Must be greater than zero.</param>
    public GateFilter Take(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        Limit = count;
        return this;
    }
}

internal readonly record struct FilterCondition(string Column, FilterOperator Operator, object? Value);
