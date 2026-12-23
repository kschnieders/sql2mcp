namespace Sql2Mcp.UnitTests.Support;

public class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? City { get; set; }

    // Wird in keinem Gate freigegeben. Daran prüfen die Tests, dass nichts durchrutscht.
    public string? Email { get; set; }
}

/// <summary>The gate from the README, so that the tests check exactly what is promised there.</summary>
public class CustomerGate : GateTable<Customer>
{
    protected override void Configure(TableBuilder<Customer> table)
    {
        table.FromTable("Customers");
        table.Describe("All customers with their name and city.");
        table.Allow(c => c.Id, c => c.Name, c => c.City);
        table.MaxRows(50);
    }

    [GateQuery("Finds customers in a given city.")]
    public Task<List<Customer>> ByCityAsync(string city)
        => QueryAsync("City = @city", new { city });
}

[Gate("Products", Description = "The product catalogue.")]
public record Product(int Id, string Name, decimal Price);
