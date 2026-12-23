namespace Sql2Mcp;

/// <summary>
/// Exposes a table. Exactly the public properties of the marked class can be read, nothing else.
/// </summary>
/// <param name="table">Name of the table or view in the database.</param>
/// <remarks>
/// Meant for simple tables. To rename columns, write your own queries or leave out
/// single properties, use <see cref="GateTable{T}"/> instead.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class GateAttribute(string table) : Attribute
{
    /// <summary>Name of the table or view in the database.</summary>
    public string Table { get; } = table;

    /// <summary>Schema of the table. Defaults to <c>dbo</c>.</summary>
    public string? Schema { get; set; }

    /// <summary>
    /// A custom name for logs and tool names. Defaults to the table name.
    /// Needed as soon as two gates point to the same table.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>A short description of the data. It is also passed on to the AI assistant.</summary>
    public string? Description { get; set; }

    /// <summary>Maximum number of rows per query. With 0, <see cref="Sql2McpOptions.DefaultMaxRows"/> applies.</summary>
    public int MaxRows { get; set; }
}
