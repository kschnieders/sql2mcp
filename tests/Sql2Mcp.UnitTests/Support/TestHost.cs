using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sql2Mcp.Core;

namespace Sql2Mcp.UnitTests.Support;

/// <summary>Sets up the services the way an application would, only with the fake database behind them.</summary>
internal sealed class TestHost : IDisposable
{
    private readonly ServiceProvider _provider;

    private TestHost(ServiceProvider provider, FakeDatabase database, ListLoggerProvider logs)
    {
        _provider = provider;
        Database = database;
        Logs = logs;
    }

    public FakeDatabase Database { get; }

    public ListLoggerProvider Logs { get; }

    public static TestHost Create(
        Action<Sql2McpBuilder> gates,
        Action<Sql2McpOptions>? configure = null,
        FakeDatabase? database = null)
    {
        database ??= FakeDatabase.WithSampleSchema();
        var logs = new ListLoggerProvider();
        var services = new ServiceCollection();

        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug).AddProvider(logs));

        gates(services.AddSql2Mcp(options =>
        {
            options.UseSqlServer(FakeDatabase.ConnectionString);
            configure?.Invoke(options);
        }));

        services.AddSingleton<IGateDatabase>(database);

        // Mit Scope-Prüfung, weil eine echte Anwendung in der Entwicklung genauso läuft.
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return new TestHost(provider, database, logs);
    }

    public T Get<T>()
        where T : notnull => _provider.GetRequiredService<T>();

    /// <summary>Runs the startup validation, the way the host does when it starts.</summary>
    public Task StartAsync() => _provider.GetServices<IHostedService>().OfType<StartupValidator>().Single().StartAsync(CancellationToken.None);

    public void Dispose() => _provider.Dispose();

    /// <summary>The evaluated configuration of a gate, without services and without a database.</summary>
    public static GateDefinition Define<TGate>(Sql2McpOptions? options = null)
        where TGate : IGate, new() => new TGate().BuildDefinition(options ?? new Sql2McpOptions());
}
