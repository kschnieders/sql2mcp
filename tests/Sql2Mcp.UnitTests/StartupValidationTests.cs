using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class StartupValidationTests
{
    [Fact]
    public async Task Startup_WithMatchingGates_Succeeds()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>().AddGate<Product>());

        await host.StartAsync();
    }

    [Fact]
    public async Task Startup_ReportsAMisspelledColumnWithASuggestion()
    {
        using var host = TestHost.Create(gates => gates.AddGate<TypoGate>());

        var error = await Assert.ThrowsAsync<GateValidationException>(host.StartAsync);

        // Die Meldung wird wortgenau geprüft, weil das README sie so zeigt.
        Assert.Equal(
            """
            sql2mcp found 1 problem:

              TypoGate: column 'Citty' does not exist in table 'Customers'.
              Did you mean 'City'?
            """.ReplaceLineEndings(),
            error.Message.ReplaceLineEndings());
    }

    [Fact]
    public async Task Startup_ReportsAllMissingTablesAndColumnsAtOnce()
    {
        using var host = TestHost.Create(gates => gates
            .AddGate<TypoGate>()
            .AddGate<TwoMissingColumnsGate>()
            .AddGate<MissingTableGate>()
            .AddGate<UnconfiguredGate>());

        var error = await Assert.ThrowsAsync<GateValidationException>(host.StartAsync);

        Assert.StartsWith("sql2mcp found 6 problems:", error.Message);
        Assert.Contains(error.Problems, p => p.Contains("TypoGate: column 'Citty'"));
        Assert.Contains(error.Problems, p => p.Contains("TwoMissingColumnsGate: column 'Phone'"));
        Assert.Contains(error.Problems, p => p.Contains("TwoMissingColumnsGate: column 'Fax'"));
        Assert.Contains(error.Problems, p => p.Contains("MissingTableGate: table 'Custommers' does not exist. Did you mean 'Customers'?"));
        Assert.Contains(error.Problems, p => p.Contains("UnconfiguredGate: no table is set"));
        Assert.Contains(error.Problems, p => p.Contains("UnconfiguredGate: no columns are allowed"));
    }

    [Fact]
    public async Task Startup_ExplainsSchemaAndTableInOneString()
    {
        using var host = TestHost.Create(gates => gates.AddGate<QualifiedNameGate>());

        var error = await Assert.ThrowsAsync<GateValidationException>(host.StartAsync);

        Assert.Contains("Use FromTable(\"dbo\", \"Customers\")", error.Message);
    }

    [Fact]
    public async Task Startup_PointsToTheSchemaWhereTheTableReallyIs()
    {
        var database = new FakeDatabase().AddTable("sales", "Customers", ("Id", "int"), ("Name", "nvarchar"), ("City", "nvarchar"));
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>(), database: database);

        var error = await Assert.ThrowsAsync<GateValidationException>(host.StartAsync);

        Assert.Contains("exists in schema 'sales'", error.Message);
    }

    [Fact]
    public async Task Startup_ReportsRecordParametersThatDoNotMatchTheColumnType()
    {
        var database = new FakeDatabase().AddTable("Products", ("Id", "bigint"), ("Name", "nvarchar"), ("Price", "money"));
        using var host = TestHost.Create(gates => gates.AddGate<Product>(), database: database);

        var error = await Assert.ThrowsAsync<GateValidationException>(host.StartAsync);

        var problem = Assert.Single(error.Problems);
        Assert.Contains("column 'Id' is bigint in the database and arrives as Int64, but the constructor parameter 'Id' is Int32", problem);
    }

    [Fact]
    public async Task Startup_ReportsTwoGatesThatWouldShareAQueryName()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>().AddGate<SecondCustomerGate>());

        var error = await Assert.ThrowsAsync<GateValidationException>(host.StartAsync);

        Assert.Contains("query 'customers_list' is also defined by CustomerGate", error.Message);
    }

    [Fact]
    public async Task Startup_AdoptsTheSpellingOfTheDatabase()
    {
        var database = new FakeDatabase().AddTable("DBO", "customers", ("ID", "int"), ("NAME", "nvarchar"), ("CITY", "nvarchar"));
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>(), database: database);

        await host.StartAsync();
        await host.Get<CustomerGate>().ListAsync();

        Assert.Equal(
            "SELECT TOP (@sql2mcp_top) [ID] AS [Id], [NAME] AS [Name], [CITY] AS [City] FROM [DBO].[customers] ORDER BY [ID]",
            database.LastQuery.Sql);
    }

    [Fact]
    public async Task Startup_WhenTheDatabaseIsUnreachable_SaysSoWithoutLeakingDetailsIntoTheMessage()
    {
        var database = FakeDatabase.WithSampleSchema();
        database.Failure = new InvalidOperationException("Login failed for user 'reader' on Server=prod-sql-01");
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>(), database: database);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(host.StartAsync);

        Assert.StartsWith("sql2mcp could not read the database schema", error.Message);
        Assert.Same(database.Failure, error.InnerException);
    }

    [Fact]
    public async Task Startup_WithValidationSwitchedOff_DoesNotTouchTheDatabase()
    {
        using var host = TestHost.Create(gates => gates.AddGate<TypoGate>(), options => options.ValidateOnStartup = false);

        await host.StartAsync();

        Assert.Equal(0, host.Database.SchemaReads);
    }

    [Fact]
    public async Task BrokenGate_WithValidationSwitchedOff_StillFailsOnFirstUse()
    {
        using var host = TestHost.Create(gates => gates.AddGate<UnconfiguredGate>(), options => options.ValidateOnStartup = false);

        await Assert.ThrowsAsync<GateValidationException>(() => host.Get<UnconfiguredGate>().ListAsync());
        Assert.Empty(host.Database.Queries);
    }

    public class CustomerWithTypo
    {
        public int Id { get; set; }

        public string? Citty { get; set; }
    }

    public class CustomerWithExtras
    {
        public int Id { get; set; }

        public string? Phone { get; set; }

        public string? Fax { get; set; }
    }

    private sealed class TypoGate : GateTable<CustomerWithTypo>
    {
        protected override void Configure(TableBuilder<CustomerWithTypo> table) =>
            table.FromTable("Customers").Name("typo").Allow(c => c.Id, c => c.Citty);
    }

    private sealed class TwoMissingColumnsGate : GateTable<CustomerWithExtras>
    {
        protected override void Configure(TableBuilder<CustomerWithExtras> table) =>
            table.FromTable("Customers").Name("extras").Allow(c => c.Id, c => c.Phone, c => c.Fax);
    }

    private sealed class MissingTableGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Custommers").Allow(c => c.Id);
    }

    private sealed class UnconfiguredGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table)
        {
        }
    }

    private sealed class QualifiedNameGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("dbo.Customers").Allow(c => c.Id);
    }

    private sealed class SecondCustomerGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Customers").Allow(c => c.Id, c => c.Name);
    }
}
