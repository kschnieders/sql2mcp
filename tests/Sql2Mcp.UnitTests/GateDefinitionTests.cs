using System.ComponentModel;
using Sql2Mcp.Core;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class GateDefinitionTests
{
    [Fact]
    public void GateTable_ExposesOnlyAllowedColumns()
    {
        var gate = TestHost.Define<CustomerGate>();

        Assert.Empty(gate.Problems);
        Assert.Equal(["Id", "Name", "City"], gate.Columns.Select(c => c.PropertyName));
        Assert.Equal("customers", gate.Name);
        Assert.Equal("Id", gate.Key?.PropertyName);
        Assert.Equal(50, gate.MaxRows);
    }

    [Fact]
    public void GateAttribute_ExposesExactlyThePropertiesOfTheType()
    {
        var gate = TestHost.Define<Gate<Product>>();

        Assert.Empty(gate.Problems);
        Assert.Equal(["Id", "Name", "Price"], gate.Columns.Select(c => c.PropertyName));
        Assert.Equal("Products", gate.Table);
        Assert.Equal("The product catalogue.", gate.Description);
        Assert.Equal("Product", gate.DisplayName);
    }

    [Fact]
    public void GateAttribute_CanSetNameSchemaAndLimit()
    {
        var gate = TestHost.Define<Gate<ArchivedOrder>>();

        Assert.Equal("old_orders", gate.Name);
        Assert.Equal("archive", gate.Schema);
        Assert.Equal(20, gate.MaxRows);
    }

    [Fact]
    public void Gate_WithoutMaxRows_UsesTheDefaultOf100()
    {
        Assert.Equal(100, TestHost.Define<Gate<Product>>().MaxRows);
    }

    [Fact]
    public void Gate_WithoutTimeout_UsesTheDefaultTimeout()
    {
        Assert.Equal(30, TestHost.Define<CustomerGate>().TimeoutSeconds);
    }

    [Fact]
    public void Timeout_IsRoundedUpToWholeSeconds()
    {
        // 0 hieße bei ADO.NET "kein Limit". Das darf aus einem kurzen Timeout nie werden.
        Assert.Equal(1, TestHost.Define<QuickGate>().TimeoutSeconds);
    }

    [Fact]
    public void Queries_AreNamedAfterTheirMethods()
    {
        var query = Assert.Single(TestHost.Define<CustomerGate>().Queries);

        Assert.Equal("by_city", query.Name);
        Assert.Equal("Finds customers in a given city.", query.Description);
    }

    [Fact]
    public void Gate_WithoutTableOrColumns_ReportsBothProblems()
    {
        var problems = TestHost.Define<EmptyGate>().Problems.Select(p => p.ToString()).ToList();

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("no table is set"));
        Assert.Contains(problems, p => p.Contains("no columns are allowed"));
    }

    [Fact]
    public void Record_WithColumnsLeftOut_IsReported()
    {
        var problem = Assert.Single(TestHost.Define<PartialRecordGate>().Problems);

        Assert.Contains("no parameterless constructor", problem.Message);
    }

    [Fact]
    public void Record_ColumnsFollowTheConstructorOrder()
    {
        // Dapper findet den Konstruktor nur, wenn die Spalten in dessen Reihenfolge ankommen.
        var gate = TestHost.Define<ShuffledRecordGate>();

        Assert.Empty(gate.Problems);
        Assert.Equal(["Id", "Name", "Price"], gate.Columns.Select(c => c.PropertyName));
    }

    [Fact]
    public void Key_ThatIsNotAllowed_IsReported()
    {
        var problem = Assert.Single(TestHost.Define<HiddenKeyGate>().Problems);

        Assert.Contains("key 'Id' is not allowed", problem.Message);
    }

    [Fact]
    public void Query_WithUnsupportedSignature_IsReported()
    {
        var problems = TestHost.Define<BadQueriesGate>().Problems.Select(p => p.Message).ToList();

        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.Contains("'CountAsync' must return"));
        Assert.Contains(problems, p => p.Contains("'ListAsync' would be named 'list'"));
        Assert.Contains(problems, p => p.Contains("parameter 'filter'"));
    }

    [Fact]
    public void Configure_ThatThrows_BecomesAProblemInsteadOfAnException()
    {
        var problem = Assert.Single(TestHost.Define<ThrowingGate>().Problems, p => p.Message.StartsWith("Configure failed"));

        Assert.Contains("not a simple property access", problem.Message);
    }

    [Fact]
    public void ColumnDescriptions_ComeFromTheBuilderOrTheDescriptionAttribute()
    {
        var gate = TestHost.Define<DescribedGate>();

        Assert.Equal("Set in Configure.", gate.FindColumn("Name")?.Description);
        Assert.Equal("Set by attribute.", gate.FindColumn("City")?.Description);
    }

    [Fact]
    public void SensitiveColumns_AreFlaggedUnlessConfirmed()
    {
        Assert.Equal(["Iban"], TestHost.Define<AccountGate>().UnconfirmedSensitiveColumns.Select(c => c.PropertyName));
        Assert.Empty(TestHost.Define<ConfirmedAccountGate>().UnconfirmedSensitiveColumns);
        Assert.Empty(TestHost.Define<Gate<ApiClient>>().UnconfirmedSensitiveColumns);
    }

    public class Account
    {
        public int Id { get; set; }

        public string? Iban { get; set; }
    }

    [Gate("Orders", Schema = "archive", Name = "OldOrders", MaxRows = 20)]
    public record ArchivedOrder(int Id);

    [Gate("ApiClients")]
    public record ApiClient(int Id, [AllowSensitive] string Token);

    public class Described
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        [Description("Set by attribute.")]
        public string? City { get; set; }
    }

    private sealed class QuickGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Customers").Allow(c => c.Id).Timeout(TimeSpan.FromMilliseconds(200));
    }

    private sealed class EmptyGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table)
        {
        }
    }

    private sealed class PartialRecordGate : GateTable<Product>
    {
        protected override void Configure(TableBuilder<Product> table) =>
            table.FromTable("Products").Allow(p => p.Id, p => p.Name);
    }

    private sealed class ShuffledRecordGate : GateTable<Product>
    {
        protected override void Configure(TableBuilder<Product> table) =>
            table.FromTable("Products").Allow(p => p.Price, p => p.Name, p => p.Id);
    }

    private sealed class HiddenKeyGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Customers").Allow(c => c.Name).Key(c => c.Id);
    }

    private sealed class BadQueriesGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Customers").Allow(c => c.Id);

        [GateQuery("Returns something that is not a customer.")]
        public Task<int> CountAsync() => Task.FromResult(0);

        [GateQuery("Clashes with the default query.")]
        public Task<List<Customer>> ListAsync() => base.ListAsync();

        [GateQuery("Takes an object.")]
        public Task<List<Customer>> SearchAsync(GateFilter filter) => base.ListAsync(filter);
    }

    private sealed class ThrowingGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Customers").Allow(c => c.Name.Length);
    }

    private sealed class DescribedGate : GateTable<Described>
    {
        protected override void Configure(TableBuilder<Described> table) =>
            table.FromTable("Described").Allow(d => d.Id, d => d.Name, d => d.City).Describe(d => d.Name, "Set in Configure.");
    }

    private sealed class AccountGate : GateTable<Account>
    {
        protected override void Configure(TableBuilder<Account> table) =>
            table.FromTable("Accounts").Allow(a => a.Id, a => a.Iban);
    }

    private sealed class ConfirmedAccountGate : GateTable<Account>
    {
        protected override void Configure(TableBuilder<Account> table) =>
            table.FromTable("Accounts").Allow(a => a.Id).AllowSensitive(a => a.Iban);
    }
}
