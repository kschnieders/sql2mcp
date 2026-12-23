using System.Text.Json;

namespace Sql2Mcp.IntegrationTests;

public class McpTests(SqlServerFixture database)
{
    [Fact]
    public async Task Tool_ResultsContainNoPropertiesThatAreNotAllowed()
    {
        await using var app = await TestApp.StartAsync(database, gates => gates.AddGate<CustomerGate>());

        var (isError, text) = await app.CallToolAsync("customers_by_id", new { id = 3 });

        Assert.False(isError);
        Assert.Equal("""{"rowCount":1,"rows":[{"Id":3,"Name":"Customer 3","City":"Berlin"}]}""", text);
    }

    [Fact]
    public async Task Tool_FiltersWithValuesFromTheAssistant()
    {
        await using var app = await TestApp.StartAsync(database, gates => gates.AddGate<CustomerGate>());

        var (isError, text) = await app.CallToolAsync("customers_list", new
        {
            filters = new[] { new { column = "Name", @operator = "contains", value = "DROP TABLE" } },
        });

        Assert.False(isError);
        var rows = JsonDocument.Parse(text).RootElement.GetProperty("rows");
        Assert.Equal(1000, Assert.Single(rows.EnumerateArray()).GetProperty("Id").GetInt32());
    }

    [Fact]
    public async Task Tool_ErrorsContainNoSqlOrConnectionDetails()
    {
        // Ohne Startprüfung kommt das Gate mit der falschen Tabelle bis zur ersten Abfrage durch,
        // und dort meldet SQL Server dann einen echten Fehler.
        await using var app = await TestApp.StartAsync(
            database,
            gates => gates.AddGate<MissingTableGate>(),
            options => options.ValidateOnStartup = false);

        var (isError, text) = await app.CallToolAsync("custommers_list");

        Assert.True(isError);
        Assert.Equal("The query could not be completed. The details are in the server log.", text);
        Assert.Contains(app.Logs.Messages, m => m.Contains("Invalid object name"));
    }

    [Fact]
    public async Task Tool_ReportsSlowQueriesWithoutDetails()
    {
        await using var app = await TestApp.StartAsync(database, gates => gates.AddGate<SlowGate>());

        var (isError, text) = await app.CallToolAsync("slow_rows_list", new
        {
            filters = new[] { new { column = "Noise", value = 5000 } },
        });

        Assert.True(isError);
        Assert.Equal("The query took too long and was cancelled. Try a narrower filter.", text);
    }
}
