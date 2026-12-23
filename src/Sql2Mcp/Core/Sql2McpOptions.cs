namespace Sql2Mcp;

/// <summary>Settings for sql2mcp. Set once in <c>AddSql2Mcp</c>.</summary>
public sealed class Sql2McpOptions
{
    private int _defaultMaxRows = 100;
    private TimeSpan _defaultTimeout = TimeSpan.FromSeconds(30);

    internal string? ConnectionString { get; private set; }

    /// <summary>
    /// Row limit for gates that do not set their own <c>MaxRows</c>. The default is 100.
    /// </summary>
    public int DefaultMaxRows
    {
        get => _defaultMaxRows;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _defaultMaxRows = value;
        }
    }

    /// <summary>
    /// Timeout for gates that do not set their own <c>Timeout</c>. The default is 30 seconds.
    /// </summary>
    public TimeSpan DefaultTimeout
    {
        get => _defaultTimeout;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            _defaultTimeout = value;
        }
    }

    /// <summary>
    /// Also writes the values of parameters to the log. Off by default, because they often
    /// contain personal data (names, email addresses and so on).
    /// </summary>
    public bool LogParameterValues { get; set; }

    /// <summary>
    /// Checks all gates against the database at startup and stops if something is wrong. On by default.
    /// Switching it off is only worth it for tests or tools that run without a database.
    /// </summary>
    public bool ValidateOnStartup { get; set; } = true;

    /// <summary>Sets the SQL Server database to read from.</summary>
    /// <param name="connectionString">
    /// The connection string. Ideally for a database user that can only read.
    /// </param>
    public Sql2McpOptions UseSqlServer(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        ConnectionString = connectionString;
        return this;
    }
}
