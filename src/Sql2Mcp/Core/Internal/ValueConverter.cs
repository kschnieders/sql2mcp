using System.ComponentModel;
using System.Globalization;

namespace Sql2Mcp.Core;

internal static class ValueConverter
{
    /// <summary>
    /// Converts a value to the type of the column or parameter it is meant for.
    /// </summary>
    /// <remarks>
    /// This is not a convenience, it is needed: if "abc" arrived as text for a number column, SQL Server
    /// would only fail at the comparison, with a message that should not leave the server.
    /// </remarks>
    public static bool TryConvert(object value, Type targetType, out object? result)
    {
        var target = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (target.IsInstanceOfType(value))
        {
            result = value;
            return true;
        }

        try
        {
            if (value is string text)
            {
                result = TypeDescriptor.GetConverter(target).ConvertFromInvariantString(text);
                return result is not null;
            }

            if (target.IsEnum)
            {
                result = Enum.ToObject(target, value);
                return Enum.IsDefined(target, result);
            }

            if (value is IConvertible)
            {
                result = Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
                return true;
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException or NotSupportedException)
        {
            // Passt nicht. Der Aufrufer meldet das mit einem Text, der zum jeweiligen Zusammenhang passt.
        }

        result = null;
        return false;
    }

    /// <summary>A type name that makes sense to someone who does not write C# (an AI assistant, for example).</summary>
    public static string Describe(Type type)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;

        if (target.IsEnum)
        {
            return "one of " + string.Join(", ", Enum.GetNames(target));
        }

        return Type.GetTypeCode(target) switch
        {
            TypeCode.String => "text",
            TypeCode.Boolean => "true or false",
            TypeCode.Byte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 => "a whole number",
            TypeCode.Single or TypeCode.Double or TypeCode.Decimal => "a number",
            TypeCode.DateTime => "a date and time",
            _ when target == typeof(Guid) => "a GUID",
            _ when target == typeof(DateOnly) => "a date",
            _ when target == typeof(TimeOnly) => "a time",
            _ when target == typeof(DateTimeOffset) => "a date and time",
            _ => target.Name,
        };
    }
}
