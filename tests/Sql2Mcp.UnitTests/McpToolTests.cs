using System.Text.Json;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class McpToolTests
{
    [Fact]
    public async Task Tools_AreNamedAfterGateAndQuery()
    {
        await using var app = await McpTestApp.StartAsync();
        await using var client = await app.ConnectAsync();

        var tools = await client.ListToolsAsync();

        Assert.Equal(
            ["customers_by_city", "customers_by_id", "customers_list", "products_by_id", "products_list"],
            tools.Select(t => t.Name).Order());
    }

    [Fact]
    public async Task Tools_PassDescriptionsOnToTheAssistant()
    {
        await using var app = await McpTestApp.StartAsync();
        await using var client = await app.ConnectAsync();

        var tools = (await client.ListToolsAsync()).ToDictionary(t => t.Name, t => t.Description);

        Assert.Equal("All customers with their name and city. Returns up to 50 rows per call. Columns: Id, Name, City.", tools["customers_list"]);
        Assert.Equal("Finds customers in a given city. Returns up to 50 rows per call. Columns: Id, Name, City.", tools["customers_by_city"]);
        Assert.StartsWith("The product catalogue.", tools["products_list"]);
    }

    [Fact]
    public async Task Tools_DescribeTheirArguments()
    {
        await using var app = await McpTestApp.StartAsync();
        await using var client = await app.ConnectAsync();

        var tools = (await client.ListToolsAsync()).ToDictionary(t => t.Name, t => t.JsonSchema);

        var city = tools["customers_by_city"].GetProperty("properties").GetProperty("city");
        Assert.Equal("string", city.GetProperty("type").GetString());
        Assert.Equal("city", tools["customers_by_city"].GetProperty("required")[0].GetString());

        // Der Assistent bekommt die erlaubten Spalten als feste Auswahl und muss nicht raten.
        var columns = tools["customers_list"].GetProperty("properties").GetProperty("filters")
            .GetProperty("items").GetProperty("properties").GetProperty("column").GetProperty("enum");
        Assert.Equal(["Id", "Name", "City"], columns.EnumerateArray().Select(c => c.GetString()));
    }

    [Fact]
    public async Task Results_ContainNoPropertiesThatAreNotAllowed()
    {
        await using var app = await McpTestApp.StartAsync();
        app.Database.Rows.Add(new Customer { Id = 1, Name = "Jürgen Groß", City = "Köln", Email = "secret@example.com" });

        var (isError, text) = await app.CallAsync("customers_list");

        Assert.False(isError);
        Assert.Equal("""{"rowCount":1,"rows":[{"Id":1,"Name":"Jürgen Groß","City":"Köln"}]}""", text);
    }

    [Fact]
    public async Task ListTool_AppliesFiltersSortingAndLimit()
    {
        await using var app = await McpTestApp.StartAsync();

        var (isError, _) = await app.CallAsync("customers_list", new
        {
            filters = new object[]
            {
                new { column = "City", value = "Berlin" },
                new { column = "Id", @operator = "gt", value = 10 },
            },
            orderBy = "Name",
            descending = true,
            limit = 5,
        });

        Assert.False(isError);
        Assert.EndsWith("WHERE [City] = @sql2mcp_p0 AND [Id] > @sql2mcp_p1 ORDER BY [Name] DESC", app.Database.LastQuery.Sql);
        Assert.Equal("Berlin", app.Database.LastQuery.Parameters["sql2mcp_p0"]);
        Assert.Equal(10, app.Database.LastQuery.Parameters["sql2mcp_p1"]);
        Assert.Equal(5, app.Database.LastQuery.Parameters["sql2mcp_top"]);
    }

    [Fact]
    public async Task ListTool_RejectsFilterOnColumnsThatAreNotAllowed()
    {
        await using var app = await McpTestApp.StartAsync();

        var (isError, text) = await app.CallAsync("customers_list", new { filters = new[] { new { column = "Email", value = "a@b.c" } } });

        Assert.True(isError);
        Assert.Equal("Column 'Email' cannot be used to filter. Allowed columns: Id, Name, City.", text);
        Assert.Empty(app.Database.Queries);
    }

    [Fact]
    public async Task ListTool_RejectsUnknownArguments()
    {
        await using var app = await McpTestApp.StartAsync();

        var (isError, text) = await app.CallAsync("customers_list", new { where = "1 = 1" });

        Assert.True(isError);
        Assert.StartsWith("Unknown argument 'where'.", text);
        Assert.Empty(app.Database.Queries);
    }

    [Fact]
    public async Task ListTool_FlagsWhenTheRowLimitWasReached()
    {
        await using var app = await McpTestApp.StartAsync();
        app.Database.Rows.AddRange(Enumerable.Range(1, 50).Select(i => new Customer { Id = i, Name = $"Customer {i}" }));

        var (_, text) = await app.CallAsync("customers_list");

        Assert.True(JsonDocument.Parse(text).RootElement.GetProperty("limitReached").GetBoolean());
    }

    [Fact]
    public async Task ByIdTool_LooksUpASingleRow()
    {
        await using var app = await McpTestApp.StartAsync();
        app.Database.Rows.Add(new Product(7, "Chair", 49.90m));

        var (isError, text) = await app.CallAsync("products_by_id", new { id = 7 });

        Assert.False(isError);
        Assert.Equal("""{"rowCount":1,"rows":[{"Id":7,"Name":"Chair","Price":49.90}]}""", text);
        Assert.Equal(7, app.Database.LastQuery.Parameters["sql2mcp_id"]);
    }

    [Fact]
    public async Task CustomTool_BindsArgumentsToMethodParameters()
    {
        await using var app = await McpTestApp.StartAsync();

        var (isError, _) = await app.CallAsync("customers_by_city", new { city = "Berlin" });

        Assert.False(isError);
        Assert.Equal("Berlin", app.Database.LastQuery.Parameters["city"]);
    }

    [Fact]
    public async Task CustomTool_ReportsMissingArguments()
    {
        await using var app = await McpTestApp.StartAsync();

        var (isError, text) = await app.CallAsync("customers_by_city");

        Assert.True(isError);
        Assert.Equal("Argument 'city' is required.", text);
    }

    [Fact]
    public async Task Errors_ContainNoSqlOrConnectionDetails()
    {
        await using var app = await McpTestApp.StartAsync();
        app.Database.Failure = new InvalidOperationException(
            "Invalid object name 'dbo.Customers'. SELECT TOP (50) [Id] FROM [dbo].[Customers]; Server=prod-sql-01;User Id=reader;Password=not-a-real-password");

        var (isError, text) = await app.CallAsync("customers_by_city", new { city = "Berlin" });

        Assert.True(isError);
        Assert.Equal("The query could not be completed. The details are in the server log.", text);

        // Im Log des Servers muss der Fehler dagegen vollständig stehen, sonst findet ihn niemand.
        Assert.Contains(app.Logs.Messages, m => m.Contains("Query customers_by_city failed"));
    }

    [Fact]
    public async Task Errors_ForSlowQueries_SuggestANarrowerFilter()
    {
        await using var app = await McpTestApp.StartAsync();
        app.Database.Failure = new TimeoutException("Execution Timeout Expired. Server=prod-sql-01");

        var (isError, text) = await app.CallAsync("customers_list");

        Assert.True(isError);
        Assert.Equal("The query took too long and was cancelled. Try a narrower filter.", text);
    }
}
