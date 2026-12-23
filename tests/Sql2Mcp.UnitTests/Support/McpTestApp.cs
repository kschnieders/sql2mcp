using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sql2Mcp.Core;

namespace Sql2Mcp.UnitTests.Support;

/// <summary>
/// A small web application in memory that is called through a real MCP client.
/// This way the tests check what an AI assistant really gets to see.
/// </summary>
internal sealed class McpTestApp : IAsyncDisposable
{
    private readonly WebApplication _app;

    private McpTestApp(WebApplication app, FakeDatabase database, ListLoggerProvider logs)
    {
        _app = app;
        Database = database;
        Logs = logs;
    }

    public FakeDatabase Database { get; }

    public ListLoggerProvider Logs { get; }

    public HttpClient Http => _app.GetTestClient();

    public static async Task<McpTestApp> StartAsync(
        string environment = "Development",
        bool addMcp = true,
        Action<IServiceCollection>? services = null,
        Action<WebApplication>? map = null)
    {
        var database = FakeDatabase.WithSampleSchema();
        var logs = new ListLoggerProvider();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });

        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(logs);

        var gates = builder.Services
            .AddSql2Mcp(options => options.UseSqlServer(FakeDatabase.ConnectionString))
            .AddGate<CustomerGate>()
            .AddGate<Product>();

        if (addMcp)
        {
            gates.AddMcp();
        }

        builder.Services.AddSingleton<IGateDatabase>(database);
        services?.Invoke(builder.Services);

        var app = builder.Build();

        try
        {
            (map ?? (a => a.MapSql2Mcp("/mcp")))(app);
            await app.StartAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return new McpTestApp(app, database, logs);
    }

    public async Task<McpClient> ConnectAsync(string path = "/mcp", string? apiKey = null)
    {
        var options = new HttpClientTransportOptions { Endpoint = new Uri(Http.BaseAddress!, path) };

        if (apiKey is not null)
        {
            options.AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {apiKey}" };
        }

        return await McpClient.CreateAsync(new HttpClientTransport(options, Http, loggerFactory: null, ownsHttpClient: true));
    }

    /// <summary>Calls a tool and returns whether it was an error and which text came back.</summary>
    public async Task<(bool IsError, string Text)> CallAsync(string tool, object? arguments = null)
    {
        await using var client = await ConnectAsync();

        // Über JsonElement, damit die Argumente genau so ankommen, wie ein Assistent sie als JSON schicken würde.
        var json = JsonSerializer.SerializeToElement(arguments ?? new { });
        var values = json.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);

        var result = await client.CallToolAsync(tool, values);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

        return (result.IsError == true, text);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
