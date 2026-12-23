namespace Sql2Mcp.Sample;

// Der einfache Fall: ein Attribut, und genau diese drei Spalten sind lesbar.
[Gate("Products", Description = "Products with their current price in EUR.")]
public record Product(int Id, string Name, decimal Price);
