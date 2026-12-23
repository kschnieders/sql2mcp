using System.Reflection;

namespace Sql2Mcp.Core;

/// <summary>
/// What the <see cref="TableBuilder{T}"/> has collected, without generics.
/// This lets the rest of the library work with it without knowing the row type.
/// </summary>
internal sealed class TableSettings
{
    public const string DefaultSchema = "dbo";

    public string Schema { get; set; } = DefaultSchema;

    public string? Table { get; set; }

    public string? Name { get; set; }

    public string? Description { get; set; }

    public List<ColumnSettings> Columns { get; } = [];

    public PropertyInfo? Key { get; set; }

    public int? MaxRows { get; set; }

    public TimeSpan? Timeout { get; set; }

    /// <summary>Errors that were already noticed during configuration.</summary>
    public List<(string Message, string? Hint)> Problems { get; } = [];

    public ColumnSettings Column(PropertyInfo property)
    {
        var column = Columns.FirstOrDefault(c => c.Property.Name == property.Name);

        if (column is null)
        {
            column = new ColumnSettings(property);
            Columns.Add(column);
        }

        return column;
    }
}

internal sealed class ColumnSettings(PropertyInfo property)
{
    public PropertyInfo Property { get; } = property;

    public bool Allowed { get; set; }

    public bool SensitiveConfirmed { get; set; }

    public string? ColumnName { get; set; }

    public string? Description { get; set; }
}
