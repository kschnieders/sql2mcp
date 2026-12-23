using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Sql2Mcp.IntegrationTests;

/// <summary>
/// A web application in memory with the real database behind it.
/// It starts like a normal application, including the startup validation of the gates.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
    private readonly WebApplication _app;

    private TestApp(WebApplication app, LogCollector logs)
    {
        _app = app;
        Logs = logs;
    }

    public LogCollector Logs { get; }

    public static async Task<TestApp> StartAsync(
        SqlServerFixture database,
        Action<Sql2McpBuilder> gates,
        Action<Sql2McpOptions>? configure = null)
    {
        var logs = new LogCollector();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });

        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(logs);

        var sql2Mcp = builder.Services.AddSql2Mcp(options =>
        {
            options.UseSqlServer(database.ConnectionString);
            configure?.Invoke(options);
        });

        gates(sql2Mcp);
        sql2Mcp.AddMcp();

        var app = builder.Build();

        try
        {
            app.MapSql2Mcp("/mcp");
            await app.StartAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return new TestApp(app, logs);
    }

    public T Get<T>()
        where T : notnull => _app.Services.GetRequiredService<T>();

    public async Task<(bool IsError, string Text)> CallToolAsync(string tool, object? arguments = null)
    {
        var http = _app.GetTestClient();
        var options = new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") };
        await using var client = await McpClient.CreateAsync(new HttpClientTransport(options, http, loggerFactory: null, ownsHttpClient: true));

        var json = JsonSerializer.SerializeToElement(arguments ?? new { });
        var values = json.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);

        var result = await client.CallToolAsync(tool, values);
        return (result.IsError == true, string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text)));
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

internal sealed class LogCollector : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public IReadOnlyList<string> Messages => [.. _messages];

    public ILogger CreateLogger(string categoryName) => new Collector(_messages);

    public void Dispose()
    {
    }

    private sealed class Collector(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue(formatter(state, exception) + exception);
    }
}
