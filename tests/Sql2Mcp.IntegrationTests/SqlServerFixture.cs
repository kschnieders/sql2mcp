using Dapper;
using Microsoft.Data.SqlClient;
using Sql2Mcp.IntegrationTests;
using Testcontainers.MsSql;

// Ein Container für alle Tests. SQL Server braucht zum Hochfahren gut zehn Sekunden,
// pro Testklasse wäre das zu viel Wartezeit.
[assembly: AssemblyFixture(typeof(SqlServerFixture))]

namespace Sql2Mcp.IntegrationTests;

/// <summary>Starts a SQL Server in a container and creates the tables for the tests.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    // Jede Anweisung einzeln, weil CREATE SCHEMA und CREATE VIEW allein in ihrem Batch stehen müssen.
    private static readonly string[] Setup =
    [
        """
        CREATE TABLE dbo.Customers
        (
            Id    int           NOT NULL PRIMARY KEY,
            Name  nvarchar(100) NOT NULL,
            City  nvarchar(100) NULL,
            Email nvarchar(200) NULL
        );
        """,

        // 150 Zeilen, also mehr als das Standardlimit von 100 und mehr als die 50 aus dem CustomerGate.
        """
        INSERT INTO dbo.Customers (Id, Name, City, Email)
        SELECT TOP (150)
               n,
               CONCAT(N'Customer ', n),
               CASE WHEN n % 3 = 0 THEN N'Berlin' ELSE N'Hamburg' END,
               CONCAT(N'customer', n, N'@example.com')
        FROM (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects) AS numbers;
        """,

        // Ein Kunde, der wirklich so heißt. Damit lässt sich zeigen, dass der Text als Text ankommt.
        "INSERT INTO dbo.Customers (Id, Name, City) VALUES (1000, N'''; DROP TABLE Customers; --', N'Bobby Tables Town');",

        "CREATE TABLE dbo.Products (Id int NOT NULL PRIMARY KEY, Name nvarchar(100) NOT NULL, Price decimal(10, 2) NOT NULL);",
        "INSERT INTO dbo.Products (Id, Name, Price) VALUES (1, N'Desk lamp', 39.90), (2, N'Office chair', 189.00);",

        "CREATE SCHEMA [odd schema];",

        // Schema, Tabelle und Spalten mit allem, was beim Quoten schiefgehen kann:
        // Leerzeichen, eine schließende Klammer, ein reserviertes Wort und ein Stück SQL im Namen.
        """
        CREATE TABLE [odd schema].[Order Details]]; DROP TABLE dbo.Customers --]
        (
            [Id]            int          NOT NULL PRIMARY KEY,
            [Order]] Date]  date         NOT NULL,
            [select]        nvarchar(50) NULL
        );
        """,
        "INSERT INTO [odd schema].[Order Details]]; DROP TABLE dbo.Customers --] ([Id], [Order]] Date], [select]) VALUES (1, '2026-03-01', N'first');",

        // Eine View, die praktisch nie fertig wird: Milliarden von Zeilen, und der Filter im Test passt auf keine davon.
        """
        CREATE VIEW dbo.SlowRows AS
        SELECT CHECKSUM(NEWID()) % 1000 AS Noise
        FROM sys.all_columns AS a CROSS JOIN sys.all_columns AS b CROSS JOIN sys.all_columns AS c;
        """,
    ];

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using var connection = new SqlConnection(ConnectionString);

        foreach (var statement in Setup)
        {
            await connection.ExecuteAsync(statement);
        }
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public async Task<int> CountCustomersAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        return await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.Customers");
    }
}
