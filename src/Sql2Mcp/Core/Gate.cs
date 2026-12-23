namespace Sql2Mcp;

/// <summary>
/// The gate for a class marked with <see cref="GateAttribute"/>. Inject it to query the table.
/// </summary>
/// <typeparam name="T">The class marked with <see cref="GateAttribute"/>.</typeparam>
/// <example>
/// <code>
/// [Gate("Products")]
/// public record Product(int Id, string Name, decimal Price);
///
/// app.MapGet("/products", (Gate&lt;Product&gt; products) => products.ListAsync());
/// </code>
/// </example>
public sealed class Gate<T> : GateTable<T>
    where T : class
{
    /// <inheritdoc />
    protected override void Configure(TableBuilder<T> table) => table.ConfigureFromAttribute();
}
