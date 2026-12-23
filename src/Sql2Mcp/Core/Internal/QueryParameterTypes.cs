namespace Sql2Mcp.Core;

internal static class QueryParameterTypes
{
    private static readonly HashSet<Type> Simple =
    [
        typeof(string), typeof(bool), typeof(byte), typeof(short), typeof(int), typeof(long),
        typeof(float), typeof(double), typeof(decimal), typeof(Guid),
        typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly),
    ];

    /// <summary>
    /// Custom queries can only take simple values. An AI assistant sends JSON,
    /// and with nested objects it would no longer be clear which part ends up in SQL and how.
    /// </summary>
    public static bool IsSupported(Type type)
    {
        var actual = Nullable.GetUnderlyingType(type) ?? type;
        return actual.IsEnum || Simple.Contains(actual);
    }
}
