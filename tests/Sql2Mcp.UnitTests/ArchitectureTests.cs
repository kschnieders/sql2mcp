using System.Data;
using Dapper;
using Sql2Mcp.UnitTests.Support;

namespace Sql2Mcp.UnitTests;

public class ArchitectureTests
{
    [Fact]
    public void Core_NeverDependsOnMcp()
    {
        // Geprüft wird der Quelltext, weil sich nur so auch Aufrufe mitten in einer Methode finden lassen.
        // Die Regel ist die Voraussetzung dafür, MCP später in ein eigenes Paket auslagern zu können.
        var core = Path.Combine(FindRepositoryRoot(), "src", "Sql2Mcp", "Core");
        var files = Directory.GetFiles(core, "*.cs", SearchOption.AllDirectories);

        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var source = File.ReadAllText(file);

            Assert.False(source.Contains("ModelContextProtocol", StringComparison.Ordinal), $"{Path.GetFileName(file)} uses the MCP SDK.");
            Assert.False(source.Contains("Sql2Mcp.Mcp", StringComparison.Ordinal), $"{Path.GetFileName(file)} uses the Mcp area.");
        }
    }

    [Fact]
    public void Dapper_BuildsRecordsFromColumnsInConstructorOrder()
    {
        // Darauf verlässt sich die Bibliothek bei [Gate]-Records. Ändert Dapper das irgendwann,
        // soll es hier auffallen und nicht erst bei jemandem in der Anwendung.
        using var table = new DataTable();
        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Price", typeof(decimal));
        table.Rows.Add(1, "Chair", 49.90m);

        using var reader = table.CreateDataReader();
        var product = Assert.Single(reader.Parse<Product>());

        Assert.Equal(new Product(1, "Chair", 49.90m), product);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Sql2Mcp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Sql2Mcp.slnx was not found above the test directory.");
    }
}
