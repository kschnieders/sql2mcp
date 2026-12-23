namespace Sql2Mcp.IntegrationTests;

/// <summary>The behaviour that must always hold, checked against a real SQL Server.</summary>
public class GateTests(SqlServerFixture database)
{
    private Task<TestApp> StartAsync(Action<Sql2McpOptions>? configure = null) => TestApp.StartAsync(
        database,
        gates => gates.AddGate<CustomerGate>().AddGate<CustomerName>().AddGate<Product>().AddGate<OddNamesGate>().AddGate<SlowGate>(),
        configure);

    [Fact]
    public async Task ListAsync_DoesNotReturnColumnsThatAreNotAllowed()
    {
        await using var app = await StartAsync();

        var customers = await app.Get<CustomerGate>().ListAsync();

        Assert.NotEmpty(customers);
        Assert.All(customers, c => Assert.NotEqual(string.Empty, c.Name));
        Assert.All(customers, c => Assert.Null(c.Email));
    }

    [Fact]
    public async Task ListAsync_RejectsFilterOnColumnThatIsNotAllowed()
    {
        await using var app = await StartAsync();

        await Assert.ThrowsAsync<GateFilterException>(() =>
            app.Get<CustomerGate>().ListAsync(new GateFilter().Where("Email", "customer1@example.com")));
    }

    [Fact]
    public async Task ListAsync_TreatsInjectionAttemptAsPlainText()
    {
        await using var app = await StartAsync();
        var before = await database.CountCustomersAsync();

        var found = await app.Get<CustomerGate>().ListAsync(new GateFilter().Where("Name", "'; DROP TABLE Customers; --"));

        // Die Zeile mit genau diesem Namen wird gefunden, und die Tabelle ist danach noch da.
        Assert.Equal(1000, Assert.Single(found).Id);
        Assert.Equal(before, await database.CountCustomersAsync());
    }

    [Fact]
    public async Task CustomQuery_TreatsInjectionAttemptAsPlainText()
    {
        await using var app = await StartAsync();
        var before = await database.CountCustomersAsync();

        var found = await app.Get<CustomerGate>().ByNameAsync("'; DROP TABLE Customers; --");

        Assert.Equal(1000, Assert.Single(found).Id);
        Assert.Equal(before, await database.CountCustomersAsync());
    }

    [Fact]
    public async Task ListAsync_QuotesUnusualTableAndColumnNames()
    {
        await using var app = await StartAsync();
        var before = await database.CountCustomersAsync();

        var lines = await app.Get<OddNamesGate>().ListAsync(new GateFilter().Where("Select", "first").OrderBy("OrderDate"));

        var line = Assert.Single(lines);
        Assert.Equal(new DateTime(2026, 3, 1), line.OrderDate);
        Assert.Equal(before, await database.CountCustomersAsync());
    }

    [Fact]
    public async Task ListAsync_WithoutMaxRows_ReturnsAtMost100Rows()
    {
        await using var app = await StartAsync();

        var names = await app.Get<Gate<CustomerName>>().ListAsync();

        Assert.Equal(100, names.Count);
    }

    [Fact]
    public async Task ListAsync_RespectsMaxRowsOfTheGate()
    {
        await using var app = await StartAsync();
        var gate = app.Get<CustomerGate>();

        Assert.Equal(50, (await gate.ListAsync()).Count);
        Assert.Equal(50, (await gate.ListAsync(new GateFilter().Take(5000))).Count);
        Assert.Equal(7, (await gate.ListAsync(new GateFilter().Take(7))).Count);
    }

    [Fact]
    public async Task ListAsync_FiltersAndSorts()
    {
        await using var app = await StartAsync();

        var customers = await app.Get<CustomerGate>().ListAsync(new GateFilter()
            .Where("City", "Berlin")
            .Where("Id", FilterOperator.LessThanOrEqual, 30)
            .Where("Name", FilterOperator.StartsWith, "Customer")
            .OrderBy("Id", descending: true));

        Assert.Equal([30, 27, 24, 21, 18, 15, 12, 9, 6, 3], customers.Select(c => c.Id));
    }

    [Fact]
    public async Task CustomQuery_ReturnsMatchingRowsUpToTheLimit()
    {
        await using var app = await StartAsync();

        var customers = await app.Get<CustomerGate>().ByCityAsync("Berlin");

        Assert.Equal(50, customers.Count);
        Assert.All(customers, c => Assert.Equal("Berlin", c.City));
    }

    [Fact]
    public async Task GateAttribute_ReadsRecordsAndLooksThemUpById()
    {
        await using var app = await StartAsync();
        var products = app.Get<Gate<Product>>();

        Assert.Equal([new Product(1, "Desk lamp", 39.90m), new Product(2, "Office chair", 189.00m)], await products.ListAsync());
        Assert.Equal(new Product(2, "Office chair", 189.00m), await products.GetByIdAsync(2));
        Assert.Null(await products.GetByIdAsync(99));
    }

    [Fact]
    public async Task SlowQuery_IsCancelledByTheTimeout()
    {
        await using var app = await StartAsync();

        var error = await Assert.ThrowsAsync<GateQueryException>(() =>
            app.Get<SlowGate>().ListAsync(new GateFilter().Where("Noise", 5000)));

        Assert.True(error.TimedOut);
    }

    [Fact]
    public async Task Startup_ReportsAllMissingTablesAndColumns()
    {
        var error = await Assert.ThrowsAsync<GateValidationException>(() =>
            TestApp.StartAsync(database, gates => gates.AddGate<CustomerGate>().AddGate<TypoGate>().AddGate<MissingTableGate>()));

        Assert.Equal(3, error.Problems.Count);
        Assert.Contains(error.Problems, p => p.Contains("TypoGate: column 'Citty' does not exist in table 'Customers'. Did you mean 'City'?"));
        Assert.Contains(error.Problems, p => p.Contains("TypoGate: column 'Phone' does not exist in table 'Customers'."));
        Assert.Contains(error.Problems, p => p.Contains("MissingTableGate: table 'Custommers' does not exist. Did you mean 'Customers'?"));
    }

    [Fact]
    public async Task Logging_DoesNotContainParameterValuesByDefault()
    {
        await using var app = await StartAsync();

        await app.Get<CustomerGate>().ByCityAsync("Berlin");

        Assert.Contains(app.Logs.Messages, m => m.Contains("Query customers_by_city returned 50 rows") && m.Contains("Parameters: city"));
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains("Berlin"));
    }

    [Fact]
    public async Task Logging_ContainsParameterValuesWhenSwitchedOn()
    {
        await using var app = await StartAsync(options => options.LogParameterValues = true);

        await app.Get<CustomerGate>().ByCityAsync("Berlin");

        Assert.Contains(app.Logs.Messages, m => m.Contains("Parameters: city='Berlin'"));
    }
}
