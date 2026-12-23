namespace Sql2Mcp;

/// <summary>The kinds of comparison for the default query <see cref="GateTable{T}.ListAsync"/>.</summary>
public enum FilterOperator
{
    /// <summary>Equal. With <see langword="null"/> as the value this becomes <c>IS NULL</c>.</summary>
    Equal,

    /// <summary>Not equal. With <see langword="null"/> as the value this becomes <c>IS NOT NULL</c>.</summary>
    NotEqual,

    /// <summary>Greater than.</summary>
    GreaterThan,

    /// <summary>Greater than or equal.</summary>
    GreaterThanOrEqual,

    /// <summary>Less than.</summary>
    LessThan,

    /// <summary>Less than or equal.</summary>
    LessThanOrEqual,

    /// <summary>The text contains the value. Text columns only.</summary>
    Contains,

    /// <summary>The text starts with the value. Text columns only.</summary>
    StartsWith,

    /// <summary>The text ends with the value. Text columns only.</summary>
    EndsWith,
}
