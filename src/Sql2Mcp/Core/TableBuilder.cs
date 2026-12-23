using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
using Sql2Mcp.Core;

namespace Sql2Mcp;

/// <summary>
/// Describes in <see cref="GateTable{T}.Configure"/> which table is read and what of it is visible.
/// </summary>
/// <typeparam name="T">The class a row of the table is read into.</typeparam>
public sealed class TableBuilder<T>
    where T : class
{
    internal TableBuilder()
    {
    }

    internal TableSettings Settings { get; } = new();

    /// <summary>Sets the table or view to read from. The schema is <c>dbo</c>.</summary>
    /// <param name="table">The name as it is in the database, without schema and without square brackets.</param>
    public TableBuilder<T> FromTable(string table) => FromTable(TableSettings.DefaultSchema, table);

    /// <summary>Sets the schema and the table (or view) to read from.</summary>
    /// <param name="schema">The schema, for example <c>sales</c>.</param>
    /// <param name="table">The name as it is in the database, without square brackets.</param>
    public TableBuilder<T> FromTable(string schema, string table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(table);

        Settings.Schema = schema;
        Settings.Table = table;
        return this;
    }

    /// <summary>
    /// Gives the gate its own name for logs and tool names. Defaults to the table name.
    /// This is needed as soon as two gates point to the same table.
    /// </summary>
    /// <param name="name">The name, for example <c>active_customers</c>.</param>
    public TableBuilder<T> Name(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Settings.Name = name;
        return this;
    }

    /// <summary>Describes which data the gate returns. The text is also passed on to the AI assistant.</summary>
    /// <param name="description">One or two sentences are enough.</param>
    public TableBuilder<T> Describe(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        Settings.Description = description;
        return this;
    }

    /// <summary>Describes a single column, for example its unit or its possible values.</summary>
    /// <param name="column">The property, for example <c>c => c.Status</c>.</param>
    /// <param name="description">The description of the column.</param>
    public TableBuilder<T> Describe(Expression<Func<T, object?>> column, string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        Settings.Column(PropertyOf(column)).Description = description;
        return this;
    }

    /// <summary>
    /// Allows columns to be read. Anything not listed here never shows up in a query or a result.
    /// </summary>
    /// <param name="columns">The properties, for example <c>c => c.Id, c => c.Name</c>.</param>
    public TableBuilder<T> Allow(params Expression<Func<T, object?>>[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);

        foreach (var column in columns)
        {
            Settings.Column(PropertyOf(column)).Allowed = true;
        }

        return this;
    }

    /// <summary>
    /// Allows columns whose name sounds sensitive (<c>Token</c>, <c>IBAN</c> and the like) and confirms
    /// that this is intended. With <see cref="Allow"/>, such columns would cause a warning at startup.
    /// </summary>
    /// <param name="columns">The properties that are exposed on purpose.</param>
    public TableBuilder<T> AllowSensitive(params Expression<Func<T, object?>>[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);

        foreach (var column in columns)
        {
            var settings = Settings.Column(PropertyOf(column));
            settings.Allowed = true;
            settings.SensitiveConfirmed = true;
        }

        return this;
    }

    /// <summary>Maps a property to a column that has a different name in the database.</summary>
    /// <param name="property">The property, for example <c>o => o.OrderDate</c>.</param>
    /// <param name="columnName">The column name in the database, for example <c>Order Date</c>. Without square brackets.</param>
    public TableBuilder<T> MapColumn(Expression<Func<T, object?>> property, string columnName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(columnName);

        Settings.Column(PropertyOf(property)).ColumnName = columnName;
        return this;
    }

    /// <summary>
    /// Sets the column that <see cref="GateTable{T}.GetByIdAsync"/> searches by.
    /// Not needed if the property is named <c>Id</c>.
    /// </summary>
    /// <param name="column">The key property. It must be allowed as well.</param>
    public TableBuilder<T> Key(Expression<Func<T, object?>> column)
    {
        Settings.Key = PropertyOf(column);
        return this;
    }

    /// <summary>Limits the number of rows a single query can return.</summary>
    /// <param name="count">The maximum number of rows. Must be greater than zero.</param>
    public TableBuilder<T> MaxRows(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        Settings.MaxRows = count;
        return this;
    }

    /// <summary>Limits how long a single query may run.</summary>
    /// <param name="timeout">The timeout. It is rounded up to whole seconds.</param>
    public TableBuilder<T> Timeout(TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        Settings.Timeout = timeout;
        return this;
    }

    /// <summary>Takes the settings from the <see cref="GateAttribute"/> and allows all properties.</summary>
    internal void ConfigureFromAttribute()
    {
        var type = typeof(T);
        var gate = type.GetCustomAttribute<GateAttribute>();

        if (gate is null)
        {
            Settings.Problems.Add(($"'{type.Name}' has no [Gate] attribute.", "Add [Gate(\"TableName\")] to the class, or write a GateTable for it."));
            return;
        }

        Settings.Table = gate.Table;
        Settings.Schema = gate.Schema ?? TableSettings.DefaultSchema;
        Settings.Name = gate.Name;
        Settings.Description = gate.Description ?? type.GetCustomAttribute<DescriptionAttribute>()?.Description;
        Settings.MaxRows = gate.MaxRows > 0 ? gate.MaxRows : null;

        // Bei Records hängen Attribute standardmäßig am Konstruktor-Parameter und nicht an der Property.
        // Damit [AllowSensitive] dort ohne "property:" funktioniert, schauen wir an beiden Stellen nach.
        var parameters = type.GetConstructors().SelectMany(c => c.GetParameters()).ToList();

        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            var parameter = parameters.FirstOrDefault(p => p.Name == property.Name);
            var settings = Settings.Column(property);

            settings.Allowed = true;
            settings.Description = parameter?.GetCustomAttribute<DescriptionAttribute>()?.Description;
            settings.SensitiveConfirmed =
                property.IsDefined(typeof(AllowSensitiveAttribute)) || parameter?.IsDefined(typeof(AllowSensitiveAttribute)) == true;
        }
    }

    private static PropertyInfo PropertyOf(Expression<Func<T, object?>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);

        // Bei int, decimal und Co. packt der Compiler die Property noch in eine Umwandlung nach object.
        var body = expression.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : expression.Body;

        if (body is MemberExpression { Member: PropertyInfo property, Expression: ParameterExpression })
        {
            return property;
        }

        throw new ArgumentException(
            $"'{expression}' is not a simple property access. Use the form c => c.Name.", nameof(expression));
    }
}
