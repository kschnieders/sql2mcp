using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class GateExecutionTests
{
    [Fact]
    public async Task ListAsync_ReturnsTheRowsFromTheDatabase()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());
        host.Database.Rows.Add(new Customer { Id = 1, Name = "Ada", City = "Berlin" });

        var customers = await host.Get<CustomerGate>().ListAsync();

        Assert.Equal("Ada", Assert.Single(customers).Name);
    }

    [Fact]
    public async Task ListAsync_DoesNotSelectColumnsThatAreNotAllowed()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());

        await host.Get<CustomerGate>().ListAsync();

        Assert.DoesNotContain("Email", host.Database.LastQuery.Sql);
    }

    [Fact]
    public async Task EveryQuery_RunsWithATimeout()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>(), options => options.DefaultTimeout = TimeSpan.FromSeconds(7));

        await host.Get<CustomerGate>().ByCityAsync("Berlin");

        Assert.Equal(7, host.Database.LastQuery.TimeoutSeconds);
    }

    [Fact]
    public async Task CustomQuery_PassesValuesAsParameters()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());

        await host.Get<CustomerGate>().ByCityAsync("'; DROP TABLE Customers; --");

        Assert.Contains("WHERE (City = @city)", host.Database.LastQuery.Sql);
        Assert.DoesNotContain("DROP", host.Database.LastQuery.Sql);
        Assert.Equal("'; DROP TABLE Customers; --", host.Database.LastQuery.Parameters["city"]);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullWhenNothingIsFound()
    {
        using var host = TestHost.Create(gates => gates.AddGate<Product>());

        Assert.Null(await host.Get<Gate<Product>>().GetByIdAsync(99));
    }

    [Fact]
    public async Task Logging_DoesNotContainParameterValuesByDefault()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());
        var gate = host.Get<CustomerGate>();

        await gate.ByCityAsync("Buxtehude");
        await gate.ListAsync(new GateFilter().Where("Name", "Erika Mustermann"));

        Assert.Contains(host.Logs.Messages, m => m.Contains("Query customers_by_city returned 0 rows") && m.Contains("Parameters: city"));
        Assert.Contains(host.Logs.Messages, m => m.Contains("Query customers_list") && m.Contains("Parameters: Name"));
        Assert.DoesNotContain(host.Logs.Messages, m => m.Contains("Buxtehude") || m.Contains("Mustermann"));
    }

    [Fact]
    public async Task Logging_ContainsParameterValuesOnlyWhenSwitchedOn()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>(), options => options.LogParameterValues = true);

        await host.Get<CustomerGate>().ByCityAsync("Buxtehude");

        Assert.Contains(host.Logs.Messages, m => m.Contains("Parameters: city='Buxtehude'"));
    }

    [Fact]
    public async Task FailedQuery_IsWrappedWithoutSqlInTheMessage()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());
        host.Database.Failure = new InvalidOperationException("Invalid column name 'Citty' in SELECT ... Server=prod-sql-01");

        var error = await Assert.ThrowsAsync<GateQueryException>(() => host.Get<CustomerGate>().ListAsync());

        Assert.Equal("Query 'customers_list' failed. See the inner exception for details.", error.Message);
        Assert.False(error.TimedOut);
        Assert.Same(host.Database.Failure, error.InnerException);
    }

    [Fact]
    public async Task SlowQuery_IsReportedAsTimeout()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());
        host.Database.Failure = new TimeoutException();

        var error = await Assert.ThrowsAsync<GateQueryException>(() => host.Get<CustomerGate>().ListAsync());

        Assert.True(error.TimedOut);
        Assert.Contains("took longer than 30 seconds", error.Message);
    }

    [Fact]
    public async Task CancelledQuery_ThrowsOperationCanceled()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => host.Get<CustomerGate>().ListAsync(cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task Gate_CreatedWithNew_ExplainsThatItNeedsDependencyInjection()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new CustomerGate().ListAsync());

        Assert.Contains("AddGate<CustomerGate>()", error.Message);
    }

    [Fact]
    public void SensitiveColumn_LogsAWarningOnce()
    {
        using var host = TestHost.Create(gates => gates.AddGate<TokenGate>());

        host.Get<TokenGate>();
        host.Get<TokenGate>();
        _ = host.Get<Core.GateRegistry>().GetAll();

        var warning = Assert.Single(host.Logs.Warnings);
        Assert.Contains("Gate TokenGate allows column 'ApiToken', which looks sensitive", warning);
    }

    [Fact]
    public void ConfirmedSensitiveColumn_LogsNoWarning()
    {
        using var host = TestHost.Create(gates => gates.AddGate<ConfirmedTokenGate>());

        _ = host.Get<Core.GateRegistry>().GetAll();

        Assert.Empty(host.Logs.Warnings);
    }

    public class Client
    {
        public int Id { get; set; }

        public string? ApiToken { get; set; }
    }

    private sealed class TokenGate : GateTable<Client>
    {
        protected override void Configure(TableBuilder<Client> table) =>
            table.FromTable("Clients").Allow(c => c.Id, c => c.ApiToken);
    }

    private sealed class ConfirmedTokenGate : GateTable<Client>
    {
        protected override void Configure(TableBuilder<Client> table) =>
            table.FromTable("Clients").Allow(c => c.Id).AllowSensitive(c => c.ApiToken);
    }
}
