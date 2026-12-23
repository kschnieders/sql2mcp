using Microsoft.Extensions.DependencyInjection;
using Sql2Mcp.Core;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class RegistrationTests
{
    [Fact]
    public void AddGatesFromAssembly_FindsGateClassesAndGateAttributes()
    {
        using var host = TestHost.Create(gates => gates.AddGatesFromAssemblyContaining<CustomerGate>());

        var gateTypes = host.Get<GateCatalog>().GateTypes;

        Assert.Contains(typeof(CustomerGate), gateTypes);
        Assert.Contains(typeof(Gate<Product>), gateTypes);
    }

    [Fact]
    public void AddGate_Twice_RegistersItOnce()
    {
        using var host = TestHost.Create(gates => gates.AddGate<CustomerGate>().AddGate<CustomerGate>());

        Assert.Single(host.Get<GateCatalog>().GateTypes);
    }

    [Fact]
    public void AddGate_RejectsTypesThatAreNotGates()
    {
        var builder = new ServiceCollection().AddSql2Mcp(options => options.UseSqlServer(FakeDatabase.ConnectionString));

        Assert.Throws<ArgumentException>(() => builder.AddGate<Customer>());
    }

    [Fact]
    public void AddSql2Mcp_WithoutDatabase_FailsImmediately()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSql2Mcp(_ => { }));

        Assert.Contains("UseSqlServer", error.Message);
    }

    [Fact]
    public void AddSql2Mcp_Twice_FailsImmediately()
    {
        var services = new ServiceCollection();
        services.AddSql2Mcp(options => options.UseSqlServer(FakeDatabase.ConnectionString));

        Assert.Throws<InvalidOperationException>(() => services.AddSql2Mcp(options => options.UseSqlServer(FakeDatabase.ConnectionString)));
    }

    [Fact]
    public async Task Gates_CanBeInjectedIntoSingletons()
    {
        var database = FakeDatabase.WithSampleSchema();
        var services = new ServiceCollection();
        services.AddSql2Mcp(options => options.UseSqlServer(FakeDatabase.ConnectionString)).AddGate<CustomerGate>();
        services.AddSingleton<IGateDatabase>(database);
        services.AddSingleton<Report>();

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        await provider.GetRequiredService<Report>().Customers.ListAsync();
        Assert.Single(database.Queries);
    }

    private sealed class Report(CustomerGate customers)
    {
        public CustomerGate Customers { get; } = customers;
    }
}
