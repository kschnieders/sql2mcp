namespace Sql2Mcp;

/// <summary>
/// Marks a method in a <see cref="GateTable{T}"/> as a custom query.
/// When MCP is switched on, it becomes a tool for the AI assistant.
/// </summary>
/// <param name="description">What the query returns. The text is passed to the AI assistant as it is.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class GateQueryAttribute(string description) : Attribute
{
    /// <summary>What the query returns.</summary>
    public string Description { get; } = description;

    /// <summary>
    /// A custom name for the query. By default it is derived from the method name,
    /// so <c>ByCityAsync</c> becomes <c>by_city</c>.
    /// </summary>
    public string? Name { get; set; }
}
