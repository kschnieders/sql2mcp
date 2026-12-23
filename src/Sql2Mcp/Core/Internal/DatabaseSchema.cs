namespace Sql2Mcp.Core;

/// <summary>All tables and views of the database, loaded once at startup.</summary>
internal sealed class DatabaseSchema
{
    public DatabaseSchema(IEnumerable<SchemaColumn> columns)
    {
        Tables = [.. columns
            .GroupBy(c => (c.Schema, c.Table))
            .Select(group => new SchemaTable(group.Key.Schema, group.Key.Table, [.. group]))];
    }

    public IReadOnlyList<SchemaTable> Tables { get; }

    public SchemaTable? FindTable(string schema, string table) =>
        Pick(Tables.Where(t => Same(t.Schema, schema) && Same(t.Name, table)), t => t.Schema == schema && t.Name == table);

    // Die meisten Datenbanken unterscheiden nicht zwischen "City" und "city", manche schon.
    // Deshalb gewinnt die exakte Schreibweise, und nur ohne die nehmen wir den Treffer mit anderer Schreibung.
    internal static T? Pick<T>(IEnumerable<T> candidates, Func<T, bool> isExact)
        where T : class
    {
        var list = candidates.ToList();
        return list.FirstOrDefault(isExact) ?? list.FirstOrDefault();
    }

    internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

internal sealed class SchemaTable(string schema, string name, IReadOnlyList<SchemaColumn> columns)
{
    public string Schema { get; } = schema;

    public string Name { get; } = name;

    public IReadOnlyList<SchemaColumn> Columns { get; } = columns;

    public SchemaColumn? FindColumn(string name) =>
        DatabaseSchema.Pick(Columns.Where(c => DatabaseSchema.Same(c.Column, name)), c => c.Column == name);
}
