using System.Reflection;

namespace Sql2Mcp.Core;

internal static class ParameterReader
{
    /// <summary>
    /// Reads the parameters from the object passed to <c>QueryAsync</c>, typically <c>new { city }</c>.
    /// We need the names one by one so that we can log them without their values.
    /// </summary>
    public static IReadOnlyDictionary<string, object?> Read(object? parameters)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);

        switch (parameters)
        {
            case null:
                break;

            case IEnumerable<KeyValuePair<string, object?>> pairs:
                foreach (var (name, value) in pairs)
                {
                    result[name] = value;
                }

                break;

            default:
                foreach (var property in parameters.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (property.CanRead && property.GetIndexParameters().Length == 0)
                    {
                        result[property.Name] = property.GetValue(parameters);
                    }
                }

                break;
        }

        return result;
    }
}
