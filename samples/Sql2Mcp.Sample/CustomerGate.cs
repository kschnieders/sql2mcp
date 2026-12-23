using System.ComponentModel;

namespace Sql2Mcp.Sample;

// Der Fall mit mehr Kontrolle: nur ein Teil der Spalten, ein eigenes Limit und eine eigene Abfrage.
public class CustomerGate : GateTable<Customer>
{
    protected override void Configure(TableBuilder<Customer> table)
    {
        table.FromTable("Customers");
        table.Describe("All customers with their name and city.");
        table.Allow(c => c.Id, c => c.Name, c => c.City);
        table.MaxRows(50);
    }

    // Der Wert geht immer als Parameter in die Abfrage und nie als Teil des SQL-Textes.
    [GateQuery("Finds customers in a given city.")]
    public Task<List<Customer>> ByCityAsync(
        [Description("Name of the city, for example Berlin.")] string city,
        CancellationToken cancellationToken = default)
        => QueryAsync("City = @city", new { city }, cancellationToken);
}
