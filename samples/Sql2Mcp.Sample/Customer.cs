namespace Sql2Mcp.Sample;

public class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? City { get; set; }

    // Steht in der Tabelle, wird im CustomerGate aber nicht freigegeben und bleibt deshalb immer leer.
    public string? Email { get; set; }
}
