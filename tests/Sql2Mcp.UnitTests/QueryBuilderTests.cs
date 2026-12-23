using Sql2Mcp.Core;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class QueryBuilderTests
{
    private static readonly GateDefinition Customers = TestHost.Define<CustomerGate>();

    [Fact]
    public void List_SelectsOnlyAllowedColumnsAndAlwaysHasALimit()
    {
        var query = QueryBuilder.List(Customers, filter: null);

        Assert.Equal("SELECT TOP (@sql2mcp_top) [Id], [Name], [City] FROM [dbo].[Customers] ORDER BY [Id]", query.Sql);
        Assert.Equal(50, query.Parameters["sql2mcp_top"]);
    }

    [Fact]
    public void List_PassesFilterValuesAsParameters()
    {
        var query = QueryBuilder.List(Customers, new GateFilter().Where("City", "Berlin").Where("Id", FilterOperator.GreaterThan, 10));

        Assert.EndsWith("WHERE [City] = @sql2mcp_p0 AND [Id] > @sql2mcp_p1 ORDER BY [Id]", query.Sql);
        Assert.Equal("Berlin", query.Parameters["sql2mcp_p0"]);
        Assert.Equal(10, query.Parameters["sql2mcp_p1"]);
    }

    [Fact]
    public void List_TreatsInjectionAttemptsAsPlainText()
    {
        const string attack = "'; DROP TABLE Customers; --";

        var query = QueryBuilder.List(Customers, new GateFilter().Where("Name", attack));

        Assert.DoesNotContain("DROP", query.Sql);
        Assert.Equal(attack, query.Parameters["sql2mcp_p0"]);
    }

    [Theory]
    [InlineData("Email")]
    [InlineData("Id; DROP TABLE Customers")]
    [InlineData("1=1 OR Name")]
    public void List_RejectsFilterOnColumnsThatAreNotAllowed(string column)
    {
        var error = Assert.Throws<GateFilterException>(() => QueryBuilder.List(Customers, new GateFilter().Where(column, "x")));

        Assert.Contains("Allowed columns: Id, Name, City", error.Message);
    }

    [Fact]
    public void List_RejectsSortingByColumnsThatAreNotAllowed()
    {
        Assert.Throws<GateFilterException>(() => QueryBuilder.List(Customers, new GateFilter().OrderBy("Email")));
    }

    [Fact]
    public void List_SortsByTheRequestedColumn()
    {
        var query = QueryBuilder.List(Customers, new GateFilter().OrderBy("name", descending: true));

        Assert.EndsWith("ORDER BY [Name] DESC", query.Sql);
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(50, 50)]
    [InlineData(5000, 50)]
    public void List_TakeCanLowerTheLimitButNeverRaiseIt(int requested, int expected)
    {
        var query = QueryBuilder.List(Customers, new GateFilter().Take(requested));

        Assert.Equal(expected, query.Parameters["sql2mcp_top"]);
    }

    [Fact]
    public void List_ComparesWithNullUsingIsNull()
    {
        var query = QueryBuilder.List(Customers, new GateFilter().Where("City", null).Where("Name", FilterOperator.NotEqual, null));

        Assert.Contains("WHERE [City] IS NULL AND [Name] IS NOT NULL", query.Sql);
    }

    [Fact]
    public void List_EscapesWildcardsInTextSearches()
    {
        var query = QueryBuilder.List(Customers, new GateFilter().Where("Name", FilterOperator.Contains, "50%_[a]"));

        Assert.Contains(@"[Name] LIKE @sql2mcp_p0 ESCAPE '\'", query.Sql);
        Assert.Equal(@"%50\%\_\[a]%", query.Parameters["sql2mcp_p0"]);
    }

    [Fact]
    public void List_RejectsTextSearchOnNumberColumns()
    {
        Assert.Throws<GateFilterException>(() => QueryBuilder.List(Customers, new GateFilter().Where("Id", FilterOperator.Contains, "1")));
    }

    [Fact]
    public void List_ConvertsValuesToTheColumnType()
    {
        var query = QueryBuilder.List(Customers, new GateFilter().Where("Id", "42"));

        Assert.Equal(42, query.Parameters["sql2mcp_p0"]);
    }

    [Fact]
    public void List_RejectsValuesThatDoNotFitTheColumnType()
    {
        var error = Assert.Throws<GateFilterException>(() => QueryBuilder.List(Customers, new GateFilter().Where("Id", "abc")));

        Assert.Equal("The value for column 'Id' must be a whole number.", error.Message);
    }

    [Fact]
    public void Names_AreQuotedSoTheyCannotBreakOutOfTheBrackets()
    {
        var query = QueryBuilder.List(TestHost.Define<OddNamesGate>(), new GateFilter().Where("Date", "2026-01-01"));

        Assert.StartsWith(
            "SELECT TOP (@sql2mcp_top) [Id], [Order]] Date] AS [Date] FROM [odd]]schema].[Order Details]]; DROP TABLE x --] WHERE [Order]] Date] = @sql2mcp_p0",
            query.Sql);
    }

    [Fact]
    public void ById_FiltersByTheKeyAndReturnsOneRow()
    {
        var query = QueryBuilder.ById(Customers, "7");

        Assert.EndsWith("WHERE [Id] = @sql2mcp_id", query.Sql);
        Assert.Equal(7, query.Parameters["sql2mcp_id"]);
        Assert.Equal(1, query.Parameters["sql2mcp_top"]);
    }

    [Fact]
    public void ById_WithoutKey_ExplainsHowToSetOne()
    {
        var error = Assert.Throws<InvalidOperationException>(() => QueryBuilder.ById(TestHost.Define<KeylessGate>(), 1));

        Assert.Contains("table.Key(...)", error.Message);
    }

    [Fact]
    public void Custom_WrapsTheConditionAndKeepsTheLimit()
    {
        var query = QueryBuilder.Custom(Customers, "City = @city OR City IS NULL", new Dictionary<string, object?> { ["city"] = "Berlin" });

        Assert.Equal(
            "SELECT TOP (@sql2mcp_top) [Id], [Name], [City] FROM [dbo].[Customers] WHERE (City = @city OR City IS NULL) ORDER BY [Id]",
            query.Sql);
        Assert.Equal("Berlin", query.Parameters["city"]);
        Assert.Equal(50, query.Parameters["sql2mcp_top"]);
    }

    [Fact]
    public void Custom_RejectsParameterNamesThatCollideWithOurOwn()
    {
        Assert.Throws<ArgumentException>(() =>
            QueryBuilder.Custom(Customers, "Id = @sql2mcp_top", new Dictionary<string, object?> { ["sql2mcp_top"] = 1_000_000 }));
    }

    public class Order
    {
        public int Id { get; set; }

        public DateTime Date { get; set; }
    }

    private sealed class OddNamesGate : GateTable<Order>
    {
        protected override void Configure(TableBuilder<Order> table) =>
            table.FromTable("odd]schema", "Order Details]; DROP TABLE x --")
                .Allow(o => o.Id, o => o.Date)
                .MapColumn(o => o.Date, "Order] Date");
    }

    private sealed class KeylessGate : GateTable<Customer>
    {
        protected override void Configure(TableBuilder<Customer> table) =>
            table.FromTable("Customers").Allow(c => c.Name);
    }
}
