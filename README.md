# sql2mcp

**Expose exactly the SQL Server data you choose, to your own code and to AI assistants.**

sql2mcp is a .NET library for building safe, read-only access to an existing SQL Server database. You write small classes called *gates* that define which tables and columns can be read. When you want an AI assistant to use them, you switch on the built-in [MCP](https://modelcontextprotocol.io) endpoint. Your gates stay the same.

> **Status:** early. The package is not on nuget.org yet and the API may still change.

## Why sql2mcp?

- **Lives in your app.** Add a package, not another server to run.
- **Closed by default.** Only the tables and columns you allow can be read.
- **Little code.** One attribute covers a simple table. A class gives you full control.
- **MCP when you need it.** Built in, but off until you enable it.
- **Helpful errors.** Mistakes in a gate show up at startup, not in production.

## Quick start

### 1. Describe a simple table

```csharp
// Only the properties listed here can be read.
[Gate("Products")]
public record Product(int Id, string Name, decimal Price);
```

### 2. Write a gate when you need more control

```csharp
public class CustomerGate : GateTable<Customer>
{
    protected override void Configure(TableBuilder<Customer> table)
    {
        table.FromTable("Customers");
        table.Describe("All customers with their name and city.");
        table.Allow(c => c.Id, c => c.Name, c => c.City);
        table.MaxRows(50);
    }

    // Values are always passed as parameters, never as SQL text.
    [GateQuery("Finds customers in a given city.")]
    public Task<List<Customer>> ByCityAsync(string city)
        => QueryAsync("City = @city", new { city });
}
```

### 3. Register your gates

```csharp
builder.Services
    .AddSql2Mcp(options => options.UseSqlServer(connectionString))
    .AddGatesFromAssemblyContaining<CustomerGate>();
```

You can now inject `CustomerGate` anywhere in your application:

```csharp
var customers = await customerGate.ByCityAsync("Berlin");
```

A type with the `[Gate]` attribute is injected as `Gate<Product>`.

### 4. Turn on MCP (optional)

```csharp
builder.Services
    .AddSql2Mcp(options => options.UseSqlServer(connectionString))
    .AddGatesFromAssemblyContaining<CustomerGate>()
    .AddMcp();

app.MapSql2Mcp("/mcp").RequireAuthorization();
```

AI assistants can now call your gates as tools, and nothing else. The tools are named after the gate and the query, for example `customers_by_city`.

## Default queries

Every gate comes with two queries, so you only write your own for special cases.

```csharp
// A filtered and sorted list. Only allowed columns can be used here.
var berlin = await customerGate.ListAsync(new GateFilter()
    .Where(nameof(Customer.City), "Berlin")
    .OrderBy(nameof(Customer.Name))
    .Take(10));

// A single row by its key. The key is the property named Id, or the one you set with table.Key(...).
var customer = await customerGate.GetByIdAsync(42);
```

Over MCP these are the tools `customers_list` and `customers_by_id`.

## Mistakes show up at startup

sql2mcp compares every gate with the database when the application starts. If something does not fit, the application stops and lists everything at once:

```text
sql2mcp found 1 problem:

  CustomerGate: column 'Citty' does not exist in table 'Customers'.
  Did you mean 'City'?
```

Columns with names like `Password`, `Token` or `IBAN` cause a warning in the log. If you allow such a column on purpose, use `table.AllowSensitive(...)` and the warning goes away.

## Security

- Access is read-only.
- Tables and columns are hidden unless you allow them.
- AI assistants can only call your queries. They cannot send SQL.
- Every query has a row limit and a timeout. Without your own setting that is 100 rows and 30 seconds.
- Outside development, the MCP endpoint requires authorization. Without it the application does not start.
- Logs contain the names of query parameters, not their values.

Also use a database user that only has read permissions. sql2mcp controls what your gates expose, but it does not replace database security.

## Requirements

- .NET 10
- SQL Server
- ASP.NET Core

## Building and testing

```
dotnet build Sql2Mcp.slnx
dotnet test --project tests/Sql2Mcp.UnitTests
dotnet test --project tests/Sql2Mcp.IntegrationTests
```

The unit tests need nothing but the .NET SDK. The integration tests start SQL Server in a container, so they need Docker.

A runnable example is in [samples/Sql2Mcp.Sample](samples/Sql2Mcp.Sample).

## License

[MIT](LICENSE)
