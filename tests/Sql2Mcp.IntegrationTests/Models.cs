namespace Sql2Mcp.IntegrationTests;

public class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? City { get; set; }

    // In der Tabelle gefüllt, aber in keinem Gate freigegeben.
    public string? Email { get; set; }
}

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

    [GateQuery("Finds customers by their exact name.")]
    public Task<List<Customer>> ByNameAsync(string name)
        => QueryAsync("Name = @name", new { name });
}

/// <summary>The same table without its own limit, to check the default limit.</summary>
[Gate("Customers", Name = "customer_names")]
public record CustomerName(int Id, string Name);

[Gate("Products")]
public record Product(int Id, string Name, decimal Price);

public class OrderLine
{
    public int Id { get; set; }

    public DateTime OrderDate { get; set; }

    public string? Select { get; set; }
}

public class OddNamesGate : GateTable<OrderLine>
{
    protected override void Configure(TableBuilder<OrderLine> table)
    {
        table.FromTable("odd schema", "Order Details]; DROP TABLE dbo.Customers --");
        table.Allow(o => o.Id, o => o.OrderDate, o => o.Select);
        table.MapColumn(o => o.OrderDate, "Order] Date");
        table.MapColumn(o => o.Select, "select");
    }
}

public class SlowRow
{
    public int Noise { get; set; }
}

public class SlowGate : GateTable<SlowRow>
{
    protected override void Configure(TableBuilder<SlowRow> table)
    {
        table.FromTable("SlowRows");
        table.Allow(r => r.Noise);
        table.Timeout(TimeSpan.FromSeconds(1));
    }
}

public class CustomerWithTypos
{
    public int Id { get; set; }

    public string? Citty { get; set; }

    public string? Phone { get; set; }
}

public class TypoGate : GateTable<CustomerWithTypos>
{
    protected override void Configure(TableBuilder<CustomerWithTypos> table)
    {
        table.FromTable("Customers").Name("typos");
        table.Allow(c => c.Id, c => c.Citty, c => c.Phone);
    }
}

public class MissingTableGate : GateTable<Customer>
{
    protected override void Configure(TableBuilder<Customer> table)
    {
        table.FromTable("Custommers");
        table.Allow(c => c.Id);
    }
}
